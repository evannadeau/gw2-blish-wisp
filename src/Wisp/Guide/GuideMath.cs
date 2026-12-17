// The pure part of the in-world wisp: where it wants to be, and how it moves there. No Blish or MonoGame
// types (plain floats), so the test project compiles this file directly. The bearing to the target comes
// from DirectionMath, the same code the Target List arrow uses, so the wisp and the arrow cannot disagree.
using System;
using Wisp.Services;

namespace Wisp.Guide
{
    // A point in Blish world space: metres, X east, Y north, Z up (the space of PlayerCharacter.Position).
    public readonly struct GuidePoint
    {
        public GuidePoint(float x, float y, float z)
        {
            this.X = x;
            this.Y = y;
            this.Z = z;
        }

        public float X { get; }

        public float Y { get; }

        public float Z { get; }
    }

    public static class GuideMath
    {
        // How far ahead of the player, toward the target, the wisp floats.
        public const float LeadMetres = 1.75f;

        // Within this ground distance of the target the wisp stops leading and hovers at the target.
        public const float HoverWithinMetres = DirectionMath.ArrivedGroundMetres;

        // Above the player's position (their feet) while leading: about chest height.
        public const float ChestHeight = 1.2f;

        // Above a target of known height while hovering over it.
        public const float HoverHeightAboveTarget = 1.2f;

        // The gentle vertical bob: amplitude in metres, speed in radians per second.
        public const float BobAmplitude = 0.08f;
        public const float BobRadiansPerSecond = 2.4f;

        // Where the wisp wants to be this frame. anchoredToPlayer is true while it leads (its point moves with
        // the player, so the follower compensates for lag) and false while it hovers over the target.
        // bobPhase is radians; pass clock * BobRadiansPerSecond.
        public static GuidePoint Desired(GuidePoint player, GuidePoint target, bool heightKnown, float bobPhase, out bool anchoredToPlayer)
        {
            // Facing is irrelevant here (only the compass angle and ground distance are used), so any usable
            // vector will do.
            var bearing = DirectionMath.Compute(player.X, player.Y, player.Z, 0f, 1f, target.X, target.Y, target.Z, heightKnown);
            var bob = BobAmplitude * (float)Math.Sin(bobPhase);

            if (bearing.GroundMetres < HoverWithinMetres)
            {
                anchoredToPlayer = false;
                var z = heightKnown ? target.Z + HoverHeightAboveTarget : player.Z + ChestHeight;
                return new GuidePoint(target.X, target.Y, z + bob);
            }

            anchoredToPlayer = true;
            var dirX = (float)Math.Sin(bearing.CompassRadians);
            var dirY = (float)Math.Cos(bearing.CompassRadians);
            return new GuidePoint(player.X + (dirX * LeadMetres), player.Y + (dirY * LeadMetres), player.Z + ChestHeight + bob);
        }
    }

    // Moves the wisp toward its desired point, smoothly and independent of the frame rate.
    //
    // The player's position arrives from Mumble in steps, not continuously, so following it directly looks
    // jittery. An exponential follow smooths that, but on its own it trails a moving target by speed / rate
    // metres; while the wisp leads the player that lag would eat the lead. So the follower also estimates
    // the player's ground velocity (itself smoothed) and aims that much further ahead while anchored to the
    // player, which cancels the lag at a steady walk or run.
    public sealed class WispFollower
    {
        // Follow speed: the share of the remaining gap closed per second is 1 - e^-rate.
        public const float FollowRate = 8f;

        // How quickly the player's velocity estimate settles.
        public const float VelocityRate = 6f;

        // One frame is never treated as longer than this (a hitch must not fling the wisp).
        public const float MaxStepSeconds = 0.25f;

        // A player move bigger than this in one frame is a teleport (waypoint, map change): snap, don't glide.
        public const float SnapMetres = 15f;

        private GuidePoint position;
        private GuidePoint lastPlayer;
        private bool started;
        private bool havePlayer;
        private float velocityX;
        private float velocityY;

        public GuidePoint Position => this.position;

        public void Reset()
        {
            this.started = false;
            this.havePlayer = false;
            this.velocityX = 0f;
            this.velocityY = 0f;
        }

        public GuidePoint Step(float dt, GuidePoint player, GuidePoint desired, bool anchoredToPlayer)
        {
            if (dt <= 0f)
            {
                return this.started ? this.position : desired;
            }

            if (dt > MaxStepSeconds)
            {
                dt = MaxStepSeconds;
            }

            var teleported = false;
            if (this.havePlayer)
            {
                var dx = player.X - this.lastPlayer.X;
                var dy = player.Y - this.lastPlayer.Y;
                if (((dx * dx) + (dy * dy)) > SnapMetres * SnapMetres)
                {
                    teleported = true;
                }
                else
                {
                    var k = 1f - (float)Math.Exp(-VelocityRate * dt);
                    this.velocityX += ((dx / dt) - this.velocityX) * k;
                    this.velocityY += ((dy / dt) - this.velocityY) * k;
                }
            }

            this.lastPlayer = player;
            this.havePlayer = true;

            if (!this.started || teleported)
            {
                this.started = true;
                this.velocityX = 0f;
                this.velocityY = 0f;
                this.position = desired;
                return this.position;
            }

            var target = desired;
            if (anchoredToPlayer)
            {
                // Exact steady-state lag of this discrete filter for a target moving at constant speed.
                var a = 1f - (float)Math.Exp(-FollowRate * dt);
                var lagSeconds = dt * (1f - a) / a;
                target = new GuidePoint(desired.X + (this.velocityX * lagSeconds), desired.Y + (this.velocityY * lagSeconds), desired.Z);
            }

            var f = 1f - (float)Math.Exp(-FollowRate * dt);
            this.position = new GuidePoint(
                this.position.X + ((target.X - this.position.X) * f),
                this.position.Y + ((target.Y - this.position.Y) * f),
                this.position.Z + ((target.Z - this.position.Z) * f));
            return this.position;
        }
    }
}
