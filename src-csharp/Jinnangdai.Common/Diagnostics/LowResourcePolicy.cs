namespace Jinnangdai.Common.Diagnostics;

#if NETFRAMEWORK || JND_NATIVE_LAUNCHER
internal static class LowResourcePolicy
#else
public static class LowResourcePolicy
#endif
{
    public static bool IsLowResource(ulong? totalPhysicalBytes, int logicalProcessors) => logicalProcessors <= 2 ||
        totalPhysicalBytes is { } bytes && bytes <= 8UL * 1024 * 1024 * 1024;
}
