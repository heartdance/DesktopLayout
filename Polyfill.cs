namespace DesktopLayout;

/// <summary>
/// Small helpers for APIs the app uses that .NET Framework 4.8 does not ship
/// (<c>Math.Clamp</c> is .NET Core+). Lives in the root namespace so every file can call it
/// without a using directive.
/// </summary>
internal static class MathX
{
    public static int Clamp(int value, int min, int max) => value < min ? min : value > max ? max : value;

    public static double Clamp(double value, double min, double max) => value < min ? min : value > max ? max : value;
}
