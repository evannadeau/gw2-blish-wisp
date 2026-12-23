using System;
using Blish_HUD;
using Gw2Sharp.Mumble;

namespace Wisp.Guide
{
    // Reads the game's live character and camera from Blish's own Mumble client, when a module keeps it live (BhudLens does,
    // from RTAPI). Straight from the client: Blish's PlayerCamera and PlayerCharacter only follow it on Mumble ticks, which
    // is what made the World wisp jitter. Game thread only.
    internal static class LiveCamera
    {
        private static Type checkedType;
        private static bool checkedLive;

        // Asked every frame, so the answer is kept until the client's type changes (assembly names allocate).
        public static bool IsLive
        {
            get
            {
                var type = GameService.Gw2Mumble.RawClient?.GetType();
                if (type != checkedType)
                {
                    checkedType = type;
                    checkedLive = LiveWispStatus.IsLiveClient(type?.Assembly.GetName().Name, typeof(IGw2MumbleClient).Assembly.GetName().Name);
                }

                return checkedLive;
            }
        }

        public static bool TryRead(out LiveFrame frame)
        {
            frame = default;
            if (!IsLive)
            {
                return false;
            }

            var client = GameService.Gw2Mumble.RawClient;
            var player = client.AvatarPosition;
            var camera = client.CameraPosition;
            var forward = client.CameraFront;
            return LiveFrame.TryBuild(
                MumbleSpace.ToWorld(player.X, player.Y, player.Z),
                MumbleSpace.ToWorld(camera.X, camera.Y, camera.Z),
                MumbleSpace.ToWorld(forward.X, forward.Y, forward.Z),
                (float)client.FieldOfView,
                out frame);
        }
    }
}
