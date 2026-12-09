# 游戏增量更新（补丁）

玩家装好一次完整包以后，之后的新版只下载变了的文件。

## 原理

- 每个发布版都带一份 `patch_manifest.json`，列出游戏目录里每个文件的路径、大小、SHA-256 和下载地址。
- 发版时，只有这一版新出现的文件内容会上传到这一版的 GitHub Release，文件名就是它的 SHA-256。没变的文件沿用旧版的下载地址。
- 游戏启动时会读取 `releases/latest/download/patch_manifest.json`，把它和本地文件逐个比对，只下载不一样的文件，暂存到游戏目录下的 `_update/`。
- 玩家点「安装并重启」后游戏退出，由一个 PowerShell 小脚本换上新文件、删掉新版不再需要的文件，再重开游戏。
- 不管玩家停在哪个旧版本，都能直接升级到最新版。
- 存档在 `persistentDataPath`，不在游戏目录里，补丁碰不到。需要删除的文件只限旧清单里有、新清单里没有的那些。
- 入口：游戏里「存档与高度图」页最下方的「游戏更新」卡。有新版时，状态栏也会提示。

代码：
- `Assets/EmpireCraft/Core/Patching/GamePatch.cs`：清单、比对和安装脚本。
- `Assets/EmpireCraft/UI/Runtime/GameUpdater.cs`：检查、下载和安装。

## 发版步骤

1. 在 Unity 里打包：`Tools → ORBIS → 2D World → 4 Build Windows player`，每次都打到同一个文件夹。
2. 第一次发版，要生成完整包给新玩家：

   ```powershell
   python Tools/Patch/make_patch.py --build D:/Builds/EmpireCraft --version 0.9.0 --first --zip --publish
   ```

3. 以后每次发版：

   ```powershell
   python Tools/Patch/make_patch.py --build D:/Builds/EmpireCraft --version 0.9.1 --notes "修正国旗汉字；丝路改成紫色绸带" --zip --publish
   ```

   脚本会从最新 Release 下载上一版清单，把新出现的文件复制到 `<build>/../patch_out/v0.9.1/`，再用 `gh release create` 上传。
   上传的是清单、新文件和 `--zip` 生成的完整包。不加 `--publish` 只生成，不上传。

注意事项：
- 旧的 Release 不要删。新版清单里没变的文件仍然指向旧 Release 的下载地址。
- 补丁更新只认非预发布（pre-release）的最新 Release。
- 测试时，可以在游戏目录放一个 `update_url.txt`，写入另一个清单地址。生成清单时，用 `--base-url` 改文件的下载前缀。
