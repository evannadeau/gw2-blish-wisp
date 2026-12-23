// The promoted 0.10.0 form of the chore/wisp-guide-spike entity (f4cfed6). 0.17.5: drawn only from live positions
// (LiveCamera). The Mumble-driven version, its smoothing and Wisp's own Nexus feed are gone; without live positions the
// guide shows the 2D wisp instead (WispGuideService).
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
    /// IEntity interface (no Billboard class), so it draws its own quad with AlphaTestEffect. Where it floats and
    /// where it sits is GuideMath (pure, tested); this class only reads the live camera, builds the quad and draws it. Blish world space: metres, X/Y horizontal, Z up.
    /// </summary>
    internal sealed class WispGuideEntity : IEntity
    {
        private static readonly Logger Logger = Logger.GetLogger<WispGuideEntity>();

        private static readonly short[] Indices = { 0, 1, 2, 2, 1, 3 };

        private readonly AsyncTexture2D texture;
        private readonly VertexPositionTexture[] verts = new VertexPositionTexture[4];
        private readonly LeadDirection direction = new LeadDirection();
        private readonly Stopwatch stopwatch = Stopwatch.StartNew();

        // Only while the 3D layer is captured: in front of whatever is drawn there already, and leaving its own depth behind,
        // which is what BhudLens shifts it by.
        private readonly DepthStencilState writeDepth = new DepthStencilState { DepthBufferFunction = CompareFunction.Always, DepthBufferWriteEnable = true };
        private readonly ShiftDepth shiftDepth = new ShiftDepth();

        private AlphaTestEffect effect;
        private bool hasTarget;
        private GuidePoint target;
        private bool heightKnown;
        private bool active;
        private bool retired;
        private double clock;
        private double lastRenderSeconds = -1;
        private float drawOrder;
        private bool drawnThisFrame; // the quad is built once per Update; a second Render that frame draws the same one
        private readonly SettingEntry<WispLayer> layer;
        private readonly SettingEntry<WispTrailing> trailing;
        private readonly TrailSpring spring = new TrailSpring();
        private WispOverlayControl overlay; // paints nothing unless the wisp goes on the UI layer
        private bool drawnOnOverlay;
        private bool captured;
        private string loggedWhere;
        private Matrix frameView;
        private Matrix frameProjection;

        public WispGuideEntity(AsyncTexture2D texture, SettingEntry<WispLayer> layer, SettingEntry<WispTrailing> trailing)
        {
            this.texture = texture;
            this.layer = layer;
            this.trailing = trailing;
            this.overlay = new WispOverlayControl(texture);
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
        public void NotifyMapChanged() => this.direction.Reset();

        /// <summary>
        /// Stops drawing and releases the GPU effect. Called from the module's update, which is the game
        /// thread (where GPU resources may be disposed). Remove the entity from the world after this.
        /// </summary>
        public void Retire()
        {
            this.retired = true;
            this.overlay?.Dispose();
            this.overlay = null;
            this.effect?.Dispose();
            this.effect = null;
            this.writeDepth.Dispose();
        }

        // Visibility and resets only. Everything else happens in Render, from one camera sample (Update and
        // Render are separate passes, and Mumble ticks land between them).
        public void Update(GameTime gameTime)
        {
            this.active = false;
            this.drawnThisFrame = false;
            this.drawnOnOverlay = false;
            this.overlay?.Clear();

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
                // Out of sight: forget the held direction.
                this.direction.Reset();
                this.shiftDepth.Reset();
                this.spring.Reset();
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

            // BhudLens can render the 3D layer twice a frame, colour then depth. Both have to show the same wisp.
            if (this.drawnThisFrame)
            {
                if (!this.drawnOnOverlay)
                {
                    this.Draw(graphicsDevice, tex);
                }

                return;
            }

            // The character and the camera from the same live sample, so the wisp needs no smoothing.
            if (!LiveCamera.TryRead(out var live))
            {
                return;
            }

            // Frame time from our own steady clock: Render has no GameTime.
            var now = this.stopwatch.Elapsed.TotalSeconds;
            var elapsed = this.lastRenderSeconds < 0 ? 0 : now - this.lastRenderSeconds;
            this.clock += elapsed;
            this.lastRenderSeconds = now;

            var mounted = GameService.Gw2Mumble.PlayerCharacter.CurrentMount != MountType.None;
            this.direction.Update(live.Player, this.target, out var dirX, out var dirY);
            var p = GuideMath.Position(live.Player, this.target, this.heightKnown, mounted, dirX, dirY, (float)(this.clock * GuideMath.BobRadiansPerSecond));
            var trail = this.spring.Update(elapsed, live.Player, this.trailing.Value);
            var free = 1f - GuideMath.HoverWeight(GuideMath.GroundDistance(live.Player, this.target), GuideMath.Ahead(mounted)); // over the target it stays put
            p = new GuidePoint(p.X + (trail.X * free), p.Y + (trail.Y * free), p.Z + (trail.Z * free));
            var position = new Vector3(p.X, p.Y, p.Z);
            var camPos = new Vector3(live.Camera.X, live.Camera.Y, live.Camera.Z);

            // Grows with distance so the wisp stays readable at its lead distance.
            var half = GuideMath.QuadHalfSize(Vector3.Distance(position, camPos));

            // BhudLens draws Blish's 3D layer into a render target of its own, hides it behind the game's interface, and shifts
            // the picture from Blish's camera to the game's current one as if everything in it stood still in the world. The
            // wisp moves with the player, so that shift makes it jitter. Two ways around it, the player's choice (WispLayer):
            // paint it on Blish's UI layer, which isn't shifted (WispOverlayControl), or draw it at the distance where the
            // shift comes out right for it (ShiftDepth), with the camera BhudLens shifts from, Blish's.
            this.captured = graphicsDevice.GetRenderTargets().Length > 0;
            var onOverlay = this.captured && this.layer.Value == WispLayer.OverGameUi;
            var where = !this.captured ? "the 3D layer" : onOverlay ? "the UI layer, over BhudLens's 3D layer" : "BhudLens's 3D layer";
            if (where != this.loggedWhere)
            {
                this.loggedWhere = where;
                Logger.Info("Wisp guide: drawn from live positions on " + where);
            }

            this.drawOrder = Vector3.DistanceSquared(position, camPos);

            var further = this.shiftDepth.Update(elapsed, live.Camera, p);
            if (onOverlay)
            {
                var screen = GameService.Graphics.SpriteScreen.Size;
                this.drawnThisFrame = true;
                this.drawnOnOverlay = true;
                if (BillboardProjection.TryProject(p, half, live.Camera, live.Forward, live.FieldOfView, screen.X, screen.Y, out var x, out var y, out var sizePx))
                {
                    this.overlay?.Show(x, y, sizePx);
                }

                return;
            }

            if (this.captured)
            {
                position = camPos + ((position - camPos) * further);
                half *= further;
            }

            // Camera-facing quad axes: right = Cross(fwd, Z), up = Cross(right, fwd) (same as Blish's own camera up).
            var camFwd = new Vector3(live.Forward.X, live.Forward.Y, live.Forward.Z);
            Vector3 cr = Vector3.Cross(camFwd, Vector3.Backward);
            if (cr.LengthSquared() < 1e-6f)
            {
                return;
            }

            cr.Normalize();
            Vector3 cu = Vector3.Cross(cr, camFwd);
            cu.Normalize();

            Vector3 r = cr * half;
            Vector3 u = cu * half;
            this.verts[0] = new VertexPositionTexture(position - r + u, new Vector2(0, 0));
            this.verts[1] = new VertexPositionTexture(position + r + u, new Vector2(1, 0));
            this.verts[2] = new VertexPositionTexture(position - r - u, new Vector2(0, 1));
            this.verts[3] = new VertexPositionTexture(position + r - u, new Vector2(1, 1));

            if (this.effect == null)
            {
                // Alpha test: the quad's empty corners must not leave depth behind, or BhudLens would shift what shows through
                // them by the wisp's depth.
                this.effect = new AlphaTestEffect(graphicsDevice)
                {
                    AlphaFunction = CompareFunction.Greater,
                    ReferenceAlpha = 0,
                    VertexColorEnabled = false,
                    World = Matrix.Identity,
                    // Wisp's blue (the colour the Target List uses for progress), multiplied into the icon.
                    DiffuseColor = UiStyle.ProgressFill.ToVector3(),
                };
            }

            var cam = GameService.Gw2Mumble.PlayerCamera;
            if (this.captured)
            {
                this.frameView = cam.View;
                this.frameProjection = cam.Projection;
            }
            else
            {
                // Built the way Blish builds PlayerCamera's.
                this.frameView = Matrix.CreateLookAt(camPos, camPos + camFwd, VectorUtil.UpVectorFromCameraForward(camFwd));
                this.frameProjection = Matrix.CreatePerspectiveFieldOfView(live.FieldOfView, GameService.Graphics.AspectRatio, cam.NearPlaneRenderDistance, cam.FarPlaneRenderDistance);
            }

            this.drawnThisFrame = true;
            this.Draw(graphicsDevice, tex);
        }

        private void Draw(GraphicsDevice graphicsDevice, Texture2D tex)
        {
            this.effect.View = this.frameView;
            this.effect.Projection = this.frameProjection;
            this.effect.Texture = tex;

            var depthBefore = graphicsDevice.DepthStencilState;
            if (this.captured)
            {
                graphicsDevice.DepthStencilState = this.writeDepth;
            }

            foreach (EffectPass pass in this.effect.CurrentTechnique.Passes)
            {
                pass.Apply();
                graphicsDevice.DrawUserIndexedPrimitives(PrimitiveType.TriangleList, this.verts, 0, 4, Indices, 0, 2);
            }

            if (this.captured)
            {
                graphicsDevice.DepthStencilState = depthBefore;
            }
        }
    }
}
