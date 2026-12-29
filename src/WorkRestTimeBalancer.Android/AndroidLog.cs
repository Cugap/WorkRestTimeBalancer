using Android.Util;

namespace WorkRestTimeBalancer.Android;

internal static class AndroidLog
{
    public const string Tag = "WorkRestTimeBalancer";

    public static void Write(string message)
    {
        Log.Info(Tag, message);
    }
}
