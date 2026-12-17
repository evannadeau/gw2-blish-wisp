// The promoted 0.10.0 form of the chore/wisp-guide-spike entity (f4cfed6).
using System;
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

        private static readonly short[] Indices = { 0, 1, 2, 2, 1, 3 };

        private readonly AsyncTexture2D texture;
        private readonly VertexPositionTexture[] verts = new VertexPositionTexture[4];
        private readonly WispFollower follower = new WispFollower();

        private BasicEffect effect;
        private bool hasTarget;
        private GuidePoint target;
        private bool heightKnown;
        private bool visible;
        private bool retired;
        private double clock;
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

        public void Update(GameTime gameTime)
        {
            this.visible = false;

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
                return;
            }

            var dt = (float)gameTime.ElapsedGameTime.TotalSeconds;
            this.clock += dt;

            Vector3 playerPosition = mumble.PlayerCharacter.Position;
            Vector3 camPos = mumble.PlayerCamera.Position;
            Vector3 camFwd = mumble.PlayerCamera.Forward;

            var player = new GuidePoint(playerPosition.X, playerPosition.Y, playerPosition.Z);
            var desired = GuideMath.Desired(player, this.target, this.heightKnown, (float)(this.clock * GuideMath.BobRadiansPerSecond), out var anchored);
            var p = this.follower.Step(dt, player, desired, anchored);
            var position = new Vector3(p.X, p.Y, p.Z);

            // Camera-facing quad axes: right = Cross(fwd, Z), up = Cross(right, fwd) (same as Blish's own camera up).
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
            this.visible = true;
        }

        public void Render(GraphicsDevice graphicsDevice, IWorld world, ICamera camera)
        {
            if (this.retired)
            {
                return;
            }

            var tex = this.texture?.Texture;
            if (!this.visible || tex == null || tex.IsDisposed)
            {
                return;
            }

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

            var cam = GameService.Gw2Mumble.PlayerCamera;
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
