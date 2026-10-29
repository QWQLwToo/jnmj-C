using System;
using System.Collections.Generic;
using System.Linq;

namespace Jinnangdai.Core;

internal static class LaunchOptions
{
    internal static bool IsDebug(IEnumerable<string> args) =>
        args.Any(arg => string.Equals(arg, "--debug", StringComparison.OrdinalIgnoreCase));
}
