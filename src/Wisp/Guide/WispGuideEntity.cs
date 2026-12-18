// The promoted 0.10.0 form of the chore/wisp-guide-spike entity (f4cfed6). 0.11.1: the wisp is pinned rigidly
// to PlayerCharacter.Position each frame (see GuideMath), the pattern other Blish modules use.
using System;
using System.Diagnostics;
using Blish_HUD;
using Blish_HUD.Content;
using Blish_HUD.Entities;
using Blish_HUD.Settings;
using Gw2Sharp.Models;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Wisp.UserInterface;

namespace Wisp.Guide
{
    /// <summary>
    /// The in-world wisp: one camera-facing quad drawn in Blish's 3D world. Blish 1.x core ships only the
    /// IEntity interface (no Billboard class), so it draws its own quad with BasicEffect. Where it floats and
    /// where it sits is GuideMath (pure, tested); this class only reads Mumble, builds the quad and draws it. Blish world space: metres, X/Y horizontal, Z up.
    /// </summary>
    internal sealed class WispGuideEntity : IEntity
    {
        private static readonly Logger Logger = Logger.GetLogger<WispGuideEntity>();

        // Diagnostics: the tick-interval stats and guide line goes to the log at most this often while guiding.
        private const double LogEverySeconds = 30.0;

        private static readonly short[] Indices = { 0, 1, 2, 2, 1, 3 };

        private readonly AsyncTexture2D texture;
        private readonly VertexPositionTexture[] verts = new VertexPositionTexture[4];
        private readonly LeadDirection direction = new LeadDirection();
        private readonly TickIntervalStats tickStats = new TickIntervalStats();
        private readonly Stopwatch stopwatch = Stopwatch.StartNew();
        private readonly SettingEntry<PositionSource> positionSource;
        private readonly SettingEntry<int> smoothingMs;
        private readonly PositionSourceResolver resolver = new PositionSourceResolver();
        private readonly CameraRelativeSmoother smoother = new CameraRelativeSmoother();
        private readonly RelativeStepStats worldSteps = new RelativeStepStats();
        private readonly RelativeStepStats screenSteps = new RelativeStepStats();
        private PositionSource lastSource = PositionSource.GameRaw;

        private BasicEffect effect;
        private bool hasTarget;
        private GuidePoint target;
        private bool heightKnown;
        private bool active;
        private bool retired;
        private double clock;
        private double lastRenderSeconds = -1;
        private readonly LogGate logGate = new LogGate(LogEverySeconds);
        private float drawOrder;

        public WispGuideEntity(AsyncTexture2D texture, SettingEntry<PositionSource> positionSource, SettingEntry<int> smoothingMs)
        {
            this.texture = texture;
            this.positionSource = positionSource;
            this.smoothingMs = smoothingMs;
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

        // The map changed: the held direction is meaningless.
        public void NotifyMapChanged()
        {
            this.direction.Reset();
            this.smoother.Reset();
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
                // Out of sight: forget the held direction and the stats window.
                this.direction.Reset();
                this.tickStats.Reset();
                this.resolver.Reset();
                this.smoother.Reset();
                this.worldSteps.Reset();
                this.screenSteps.Reset();
                this.lastRenderSeconds = -1;
                this.logGate.Reset();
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

            // The wisp is pinned rigidly to one of three player positions (0.11.2 live A/B test, the setting is
            // read every frame): Blish's smoothed one, the game's raw one, or raw plus per-frame prediction.
            // The raw one needs the same axis swap Blish applies (MumbleSpace).
            var source = this.positionSource != null ? this.positionSource.Value : PositionSource.GameRaw;
            if (source != this.lastSource)
            {
                this.lastSource = source;
                this.smoother.Reset();
                this.worldSteps.Reset();
                this.screenSteps.Reset();
            }

            var pp = mumble.PlayerCharacter.Position;
            var smoothed = new GuidePoint(pp.X, pp.Y, pp.Z);
            var rawMumble = mumble.RawClient.AvatarPosition;
            var raw = MumbleSpace.ToWorld(rawMumble.X, rawMumble.Y, rawMumble.Z);
            var player = this.resolver.Resolve(source, smoothed, raw, now, (int)mumble.RawClient.Tick, (float)mumble.TimeSinceTick.TotalSeconds);
            var mounted = mumble.PlayerCharacter.CurrentMount != MountType.None;

            this.direction.Update(player, this.target, out var dirX, out var dirY);
            var p = GuideMath.Position(player, this.target, this.heightKnown, mounted, dirX, dirY, (float)(this.clock * GuideMath.BobRadiansPerSecond));

            // Camera-relative smoothing (0.11.3), read live; 0 ms is an exact bypass. The offset from the camera
            // is filtered, so a camera step moves the wisp by the same step in the same frame.
            var smoothMs = this.SmoothingMilliseconds();
            var sm = this.smoother.Apply(dt, smoothMs / 1000f, p, new GuidePoint(camPos.X, camPos.Y, camPos.Z), raw);
            var position = new Vector3(sm.X, sm.Y, sm.Z);
            this.ObserveSteps(graphicsDevice, now, position, raw, view, projection);
            this.LogDiagnostics(now, mounted, source, smoothMs);

            // Camera-facing quad axes: right = Cross(fwd, Z), up = Cross(right, fwd) (same as Blish's own camera up).
            Vector3 cr = Vector3.Cross(camFwd, Vector3.Backward);
            if (cr.LengthSquared() < 1e-6f)
            {
                return;
            }

            cr.Normalize();
            Vector3 cu = Vector3.Cross(cr, camFwd);
            cu.Normalize();

            // Grows with distance so the wisp stays readable at its lead distance.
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

        // The setting rounded to its 5 ms step and clamped to 0..100 (a hand-edited settings file can hold anything).
        private int SmoothingMilliseconds()
        {
            var ms = this.smoothingMs != null ? this.smoothingMs.Value : 0;
            return Math.Min(100, Math.Max(0, (int)Math.Round(ms / 5.0) * 5));
        }

        // Smoothness metric, the same for every source so the modes compare. The reference is the game's raw
        // player position (where the character model is drawn). Each frame we take d = wispPosition - rawPlayer
        // and record |d - dPreviousFrame|: in world metres, and in screen pixels after projecting both points
        // with the camera. A wisp that rides rigidly with the character reads ~0 (the bob adds about 0.001 m per
        // frame); a source out of phase with the character wobbles against it and the step grows.
        private void ObserveSteps(GraphicsDevice device, double now, Vector3 wisp, GuidePoint raw, Matrix view, Matrix projection)
        {
            var rawV = new Vector3(raw.X, raw.Y, raw.Z);
            var d = wisp - rawV;
            this.worldSteps.Observe(now, d.X, d.Y, d.Z);

            var vp = device.Viewport;
            var a = vp.Project(wisp, projection, view, Matrix.Identity);
            var b = vp.Project(rawV, projection, view, Matrix.Identity);
            if (a.Z > 1f || a.Z < 0f || b.Z > 1f || b.Z < 0f)
            {
                this.screenSteps.Break(); // behind the camera: no meaningful pixel
                return;
            }

            this.screenSteps.Observe(now, a.X - b.X, a.Y - b.Y, 0f);
        }

        // "Wisp guide:" line: on the first frame and then at most every LogEverySeconds, with the Mumble tick
        // interval stats, so the log shows whether jitter is bound by the game's tick rate.
        private void LogDiagnostics(double now, bool mounted, PositionSource source, int smoothMs)
        {
            if (!this.logGate.TryPass(now))
            {
                return;
            }

            var line = "Wisp guide: source " + source + ", smoothing " + smoothMs + " ms, mounted " + mounted + ", ahead " + GuideMath.Ahead(mounted).ToString("F0") + " m, height "
                + GuideMath.Height(mounted).ToString("F0") + " m";
            if (this.tickStats.TryGet(now, out var min, out var mean, out var max))
            {
                line += ", Mumble tick interval ms min/mean/max " + min.ToString("F1") + "/" + mean.ToString("F1") + "/" + max.ToString("F1") + " over " + TickIntervalStats.WindowSeconds.ToString("F0") + " s";
            }

            if (this.worldSteps.TryGet(now, out var wMean, out var wMax))
            {
                line += ", wisp step vs player per frame (world m) mean/max " + wMean.ToString("F4") + "/" + wMax.ToString("F4");
            }

            if (this.screenSteps.TryGet(now, out var sMean, out var sMax))
            {
                line += ", (screen px) mean/max " + sMean.ToString("F2") + "/" + sMax.ToString("F2");
            }

            Logger.Info(line);
        }
    }
}
