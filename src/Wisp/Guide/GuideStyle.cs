using System.ComponentModel;

namespace Wisp.Guide
{
    // Which wisp the guide shows. Only one is ever active. World is the in-world wisp (the default), which needs live
    // positions and gives way to the 2D one without them (0.17.5); Screen is always the 2D wisp, drawn in a fixed box on
    // the screen (0.12.0).
    public enum GuideStyle
    {
        [Description("World (3D)")]
        World = 0,

        [Description("Screen (2D)")]
        Screen = 1,
    }
}
