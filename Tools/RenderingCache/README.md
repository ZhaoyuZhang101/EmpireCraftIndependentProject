# Windows 编辑器地表着色器缓存

这里的 AssetBundle 由 Unity 从 `Assets/ORBIS/Resources/ORBIS/FlatWorld/LocalSurface.shader` 编译生成。Play 模式启动时会核对编辑器版本、D3D11、颜色空间、图形等级、着色器及其递归包含文件、图形设置和缓存文件摘要。校验失败时，编辑器直接使用项目中的着色器源码。

改过地表着色器后，在 Windows x64、D3D11 编辑器的非播放状态选择 **ORBIS → Rendering → Rebuild Windows terrain shader cache**。将生成的 `.bundle` 和 `.json` 一起提交。Windows Player 继续通过 Unity 的常规构建管线编译着色器。

运行现有的 `Orbis.Editor.FirstFrameTerrainValidation.Run` 时可以附加 `-requireSurfaceCache`，检查新地图、读档和演示切换后的实际地表材质是否命中缓存。
