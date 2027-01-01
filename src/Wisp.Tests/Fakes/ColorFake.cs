using System;

// The tests have no MonoGame. What GuidanceStyle, IconStyle and HelpText need of its Color.
namespace Microsoft.Xna.Framework
{
    public readonly struct Color : IEquatable<Color>
    {
        public Color(int r, int g, int b)
            : this(r, g, b, 255)
        {
        }

        private Color(int r, int g, int b, int a)
        {
            this.R = (byte)r;
            this.G = (byte)g;
            this.B = (byte)b;
            this.A = (byte)a;
        }

        public static Color White => new Color(255, 255, 255);

        public byte R { get; }

        public byte G { get; }

        public byte B { get; }

        public byte A { get; }

        public static Color operator *(Color color, float scale)
            => new Color((int)(color.R * scale), (int)(color.G * scale), (int)(color.B * scale), (int)(color.A * scale));

        public static bool operator ==(Color a, Color b) => a.Equals(b);

        public static bool operator !=(Color a, Color b) => !a.Equals(b);

        public bool Equals(Color other) => this.R == other.R && this.G == other.G && this.B == other.B && this.A == other.A;

        public override bool Equals(object obj) => obj is Color other && this.Equals(other);

        public override int GetHashCode() => (this.R << 24) | (this.G << 16) | (this.B << 8) | this.A;
    }
}
