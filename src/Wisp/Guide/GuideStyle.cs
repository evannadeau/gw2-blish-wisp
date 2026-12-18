namespace Wisp.Guide
{
    // Which wisp the guide shows. Only one is ever active. World is the in-world quad (the default);
    // Screen is the 2D wisp drawn in a fixed box on the screen (0.12.0).
    public enum GuideStyle
    {
        World = 0,
        Screen = 1,
    }
}
