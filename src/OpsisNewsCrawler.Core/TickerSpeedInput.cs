namespace OpsisNewsCrawler.Core;
public static class TickerSpeedInput
{
    public static double WheelSpeed(double current, int delta, bool pointerOver, double step = 10)
        => !pointerOver || delta == 0 ? current : Math.Clamp(current + Math.Sign(delta) * step, AppConfig.MinScrollSpeed, AppConfig.MaxScrollSpeed);
    public static int ResolveSetting(int current, int editedValue, bool edited, bool allowInheritance)
        => !edited ? current : allowInheritance ? AppConfig.CleanSpeed(editedValue) : Math.Clamp(editedValue, AppConfig.MinScrollSpeed, AppConfig.MaxScrollSpeed);
}
