namespace Bridge.Core;

// Physical desktop rectangle, including negative origins.
public readonly record struct CaptureBounds(int X, int Y, int Width, int Height)
{
    public bool IsValid => Width > 0 && Height > 0 &&
        (long)Width * Height <= 32_000_000 &&
        (long)X + Width <= int.MaxValue &&
        (long)Y + Height <= int.MaxValue;
}
