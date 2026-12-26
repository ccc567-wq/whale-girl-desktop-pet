using System.Reflection;
using System.Runtime.InteropServices;

[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]

[assembly: AssemblyTitle("鲸鱼娘桌宠")]
[assembly: AssemblyProduct("鲸鱼娘桌宠")]
[assembly: AssemblyDescription("独立陪伴、工具栏位置同步、换壁纸与收藏、目标画板")]
[assembly: AssemblyVersion(Whale.Version)]
[assembly: AssemblyFileVersion(Whale.Version)]

internal sealed partial class Whale {
    internal const string Version="2.2.1.0";
}
