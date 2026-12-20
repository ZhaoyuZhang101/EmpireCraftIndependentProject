// Generated from the EmpireCraft mod: Scripts/GeneralSystems/MapView/MapZoomLimit.cs. Do not edit by hand: Tools/PortTool/members.py rewrites it;
// see Port/manifest.json and Tools/PortTool.
using Mathf = EmpireCraft.Core.EcMath;

namespace EmpireCraft.Core
{

// 镜头最远能拉多远。原版给到地图长边的 1.1 倍(地图只占屏幕中间一小块)；图外场景开着时收到刚好看得全整张图(见 MapDeskScene)。
// 按"离最远还差多少"算大小、音量的地方(名牌、配乐、战场声)仍照原版的上限算，免得收了镜头它们跟着变
public static class MapZoomLimit
{
    // 原版的上限(同 MoveCamera.resetZoom)
    public static float Full => Mathf.Max(EmpireWorld.Current.Width, EmpireWorld.Current.Height) is var side && side > 0 ? (int)(side * 1.1f) : 130f;

    // limit 不大于零或比原版还远时用原版的
#if EC_PENDING
    public static void Apply(float limit)
    {
        MoveCamera camera = MoveCamera.instance;
        if (camera == null) return;
        float max = limit > 0f ? Mathf.Min(limit, Full) : Full;
        if (!Mathf.Approximately(camera.orthographic_size_max, max)) camera.orthographic_size_max = max;
    }
#endif
}
}
