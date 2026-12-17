// The promoted 0.10.0 form of the chore/wisp-guide-spike entity (f4cfed6). 0.10.1: position computed per frame in Render.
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
    /// how it moves is GuideMath / WispFollower (pure, tested); this class only reads Mumble, builds the quad
    /// and draws it. Blish world space: metres, X/Y horizontal, Z up.
    /// </summary>
    internal sealed class WispGuideEntity : IEntity
    {
        private static readonly Logger Logger = Logger.GetLogger<WispGuideEntity>();

        private const float HalfSize = 0.25f;     // quad half-width in metres

        // Raw and smoothed player positions further apart than this (metres, ground) are not the same reading.
        private const float RawSanityMetres = 6f;

        private static readonly short[] Indices = { 0, 1, 2, 2, 1, 3 };

        private readonly AsyncTexture2D texture;
        private readonly VertexPositionTexture[] verts = new VertexPositionTexture[4];
        private readonly WispFollower follower = new WispFollower();
        private readonly PlayerMotion motion = new PlayerMotion();
        private readonly Stopwatch stopwatch = Stopwatch.StartNew();

        private BasicEffect effect;
        private bool hasTarget;
        private GuidePoint target;
        private bool heightKnown;
        private bool active;
        private bool retired;
        private double clock;
        private double lastRenderSeconds = -1;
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

        // Visibility and resets only. The wisp's position is computed in Render, from the same Mumble tick
        // as the camera it is drawn with (Update and Render are separate passes, and Mumble ticks land between
        // them).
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
                this.follower.Reset();
                this.motion.Reset();
                this.lastRenderSeconds = -1;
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

            // Frame time from our own steady clock: Render has no GameTime.
            var now = this.stopwatch.Elapsed.TotalSeconds;
            var dt = this.lastRenderSeconds < 0 ? 0f : (float)(now - this.lastRenderSeconds);
            this.lastRenderSeconds = now;
            this.clock += dt;

            // The player's position as the game last wrote it (unsmoothed), moved forward by the velocity
            // seen between the last two ticks and the time since the tick, so it moves every frame instead
            // of in game-rate steps. PlayerCharacter.Position is a moving average over several ticks: it
            // lags the camera, which is not smoothed, and the wisp would wobble against it.
            var raw = mumble.RawClient.AvatarPosition;
            var smoothed = mumble.PlayerCharacter.Position;
            var rawPoint = new GuidePoint((float)raw.X, (float)raw.Y, (float)raw.Z);

            // Safety net: if the raw reading is not in the same space as Blish's position (or the player has
            // just teleported and the average has not caught up), use the smoothed one rather than lead the
            // wisp somewhere wrong.
            var rx = rawPoint.X - smoothed.X;
            var ry = rawPoint.Y - smoothed.Y;
            if (((rx * rx) + (ry * ry)) > RawSanityMetres * RawSanityMetres)
            {
                rawPoint = new GuidePoint(smoothed.X, smoothed.Y, smoothed.Z);
            }

            var player = this.motion.Estimate(now, (int)mumble.RawClient.Tick, rawPoint, (float)mumble.TimeSinceTick.TotalSeconds);
            var desired = GuideMath.Desired(player, this.target, this.heightKnown, (float)(this.clock * GuideMath.BobRadiansPerSecond), out var anchored);
            var p = this.follower.Step(dt, player, desired, anchored);
            var position = new Vector3(p.X, p.Y, p.Z);

            // Camera-facing quad axes: right = Cross(fwd, Z), up = Cross(right, fwd) (same as Blish's own camera up).
            Vector3 camPos = cam.Position;
            Vector3 camFwd = cam.Forward;
            Vector3 cr = Vector3.Cross(camFwd, Vector3.Backward);
            if (cr.LengthSquared() < 1e-6f)
            {
                return;
            }

            cr.Normalize();
            Vector3 cu = Vector3.Cross(cr, camFwd);
            cu.Normalize();

            Vector3 r = cr * HalfSize;
            Vector3 u = cu * HalfSize;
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

            // View and Projection from the same camera read as the position and axes above.
            this.effect.View = cam.View;
            this.effect.Projection = cam.Projection;
            this.effect.Texture = tex;

            foreach (EffectPass pass in this.effect.CurrentTechnique.Passes)
            {
                pass.Apply();
                graphicsDevice.DrawUserIndexedPrimitives(PrimitiveType.TriangleList, this.verts, 0, 4, Indices, 0, 2);
            }
        }
    }
}
