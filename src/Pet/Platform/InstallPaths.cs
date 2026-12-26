using System;
using System.IO;

// Resolve sibling tools from the installed executable. A different working
// directory (for example, Task Scheduler or Start) must not change the tools.
internal static class InstallPaths {
    internal static readonly string Output=Path.GetDirectoryName(typeof(InstallPaths).Assembly.Location);
}
