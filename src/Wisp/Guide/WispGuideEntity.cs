// The promoted 0.10.0 form of the chore/wisp-guide-spike entity (f4cfed6). 0.11.0: the wisp sits at a fixed
// world anchor and hops (WispAnchor); it no longer follows the player per frame.
using System;
using System.Diagnostics;
using Blish_HUD;
using Blish_HUD.Content;
using Blish_HUD.Entities;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Wisp.UserInterface;

namespace Wisp.Guide
{
    /// <summary>
    /// The in-world wisp: one camera-facing quad drawn in Blish's 3D world. Blish 1.x core ships only the
    /// IEntity interface (no Billboard class), so it draws its own quad with BasicEffect. Where it floats and
    /// where it sits and when it hops is GuideMath / WispAnchor (pure, tested); this class only reads Mumble, builds the quad
    /// and draws it. Blish world space: metres, X/Y horizontal, Z up.
    /// </summary>
    internal sealed class WispGuideEntity : IEntity
    {
        private static readonly Logger Logger = Logger.GetLogger<WispGuideEntity>();

        // Diagnostics: the tick-interval stats and anchor line go to the log at most this often while guiding.
        private const double LogEverySeconds = 30.0;

        private static readonly short[] Indices = { 0, 1, 2, 2, 1, 3 };

        private readonly AsyncTexture2D texture;
        private readonly VertexPositionTexture[] verts = new VertexPositionTexture[4];
        private readonly WispAnchor anchor = new WispAnchor();
        private readonly TickIntervalStats tickStats = new TickIntervalStats();
        private readonly Stopwatch stopwatch = Stopwatch.StartNew();

        private BasicEffect effect;
        private bool hasTarget;
        private GuidePoint target;
        private bool heightKnown;
        private bool active;
        private bool retired;
        private double clock;
        private double lastRenderSeconds = -1;
        private double lastLogSeconds = double.NegativeInfinity;
        private float drawOrder;

        public WispGuideEntity(AsyncTexture2D texture)
        {
            this.texture = texture;
        }

        public float DrawOrder => this.drawOrder;

        // Where to lead. Called on the main thread by WispGuideService at its own cadence; the entity moves
        // every frame regardless.
        public void SetTarget(Vector3 position, bool heightKnown)
        {
            this.target = new GuidePoint(position.X, position.Y, position.Z);
            this.heightKnown = heightKnown;
            this.hasTarget = true;
        }

        public void ClearTarget()
        {
            this.hasTarget = false;
        }

        // The map changed: the old anchor is meaningless, place the wisp afresh.
        public void NotifyMapChanged()
        {
            this.anchor.Reset();
        }

        /// <summary>
        /// Stops drawing and releases the GPU effect. Called from the module's update, which is the game
        /// thread (where GPU resources may be disposed). Remove the entity from the world after this.
        /// </summary>
        public void Retire()
        {
            this.retired = true;
            this.effect?.Dispose();
            this.effect = null;
        }

        // Visibility and resets only. Everything else happens in Render, from one camera sample (Update and
        // Render are separate passes, and Mumble ticks land between them).
        public void Update(GameTime gameTime)
        {
            this.active = false;

            if (this.retired)
            {
                return;
            }

            var mumble = GameService.Gw2Mumble;
            if (!this.hasTarget
                || !mumble.IsAvailable
                || !GameService.GameIntegration.Gw2Instance.IsInGame
                || mumble.UI.IsMapOpen)
            {
                // Out of sight: the next appearance starts at its place, not gliding in from where it was.
                this.anchor.Reset();
                this.tickStats.Reset();
                this.lastRenderSeconds = -1;
                this.lastLogSeconds = double.NegativeInfinity;
                return;
            }

            this.active = true;
        }

        public void Render(GraphicsDevice graphicsDevice, IWorld world, ICamera camera)
        {
            if (this.retired || !this.active)
            {
                return;
            }

            var tex = this.texture?.Texture;
            if (tex == null || tex.IsDisposed)
            {
                return;
            }

            var mumble = GameService.Gw2Mumble;
            var cam = mumble.PlayerCamera;

            // One camera sample for everything drawn this frame.
            Vector3 camPos = cam.Position;
            Vector3 camFwd = cam.Forward;
            var view = cam.View;
            var projection = cam.Projection;

            // Frame time from our own steady clock: Render has no GameTime.
            var now = this.stopwatch.Elapsed.TotalSeconds;
            var dt = this.lastRenderSeconds < 0 ? 0f : (float)(now - this.lastRenderSeconds);
            this.lastRenderSeconds = now;
            this.clock += dt;

            this.tickStats.Observe(now, (int)mumble.RawClient.Tick);

            // The player's position only feeds the hop decision (is the anchor still ahead?), which is
            // coarse, so the smoothed Blish position is fine. The wisp itself does not follow it.
            var pp = mumble.PlayerCharacter.Position;
            var player = new GuidePoint(pp.X, pp.Y, pp.Z);

            var hopsBefore = this.anchor.HopCount;
            var p = this.anchor.Step(dt, player, this.target, this.heightKnown);
            this.LogDiagnostics(now, player, hopsBefore);

            // The anchor is static; only the bob moves it, vertically.
            var position = new Vector3(p.X, p.Y, p.Z + GuideMath.Bob((float)(this.clock * GuideMath.BobRadiansPerSecond)));

            // Camera-facing quad axes: right = Cross(fwd, Z), up = Cross(right, fwd) (same as Blish's own camera up).
            Vector3 cr = Vector3.Cross(camFwd, Vector3.Backward);
            if (cr.LengthSquared() < 1e-6f)
            {
                return;
            }

            cr.Normalize();
            Vector3 cu = Vector3.Cross(cr, camFwd);
            cu.Normalize();

            // Grows with distance so the wisp stays readable at anchor range.
            var half = GuideMath.QuadHalfSize(Vector3.Distance(position, camPos));
            Vector3 r = cr * half;
            Vector3 u = cu * half;
            this.verts[0] = new VertexPositionTexture(position - r + u, new Vector2(0, 0));
            this.verts[1] = new VertexPositionTexture(position + r + u, new Vector2(1, 0));
            this.verts[2] = new VertexPositionTexture(position - r - u, new Vector2(0, 1));
            this.verts[3] = new VertexPositionTexture(position + r - u, new Vector2(1, 1));

            this.drawOrder = Vector3.DistanceSquared(position, camPos);

            if (this.effect == null)
            {
                this.effect = new BasicEffect(graphicsDevice)
                {
                    TextureEnabled = true,
                    VertexColorEnabled = false,
                    LightingEnabled = false,
                    World = Matrix.Identity,
                    // Wisp's blue (the colour the Target List uses for progress), multiplied into the icon.
                    DiffuseColor = UiStyle.ProgressFill.ToVector3(),
                };
            }

            this.effect.View = view;
            this.effect.Projection = projection;
            this.effect.Texture = tex;

            foreach (EffectPass pass in this.effect.CurrentTechnique.Passes)
            {
                pass.Apply();
                graphicsDevice.DrawUserIndexedPrimitives(PrimitiveType.TriangleList, this.verts, 0, 4, Indices, 0, 2);
            }
        }

        // "Wisp guide:" line: on the first frame, on each hop, and every LogEverySeconds with the Mumble tick
        // interval stats, so the log shows whether jitter is bound by the game's tick rate.
        private void LogDiagnostics(double now, GuidePoint player, int hopsBefore)
        {
            var hopped = this.anchor.HopCount != hopsBefore;
            var due = now - this.lastLogSeconds >= LogEverySeconds;
            if (!hopped && !due)
            {
                return;
            }

            this.lastLogSeconds = now;
            var line = "Wisp guide: anchor " + this.anchor.AnchorDistance(player).ToString("F0") + " m, hops " + this.anchor.HopCount
                + (hopped ? " (" + this.anchor.LastReason + ")" : string.Empty);
            if (this.tickStats.TryGet(now, out var min, out var mean, out var max))
            {
                line += ", Mumble tick interval ms min/mean/max " + min.ToString("F1") + "/" + mean.ToString("F1") + "/" + max.ToString("F1") + " over " + TickIntervalStats.WindowSeconds.ToString("F0") + " s";
            }

            Logger.Info(line);
        }
    }
}
