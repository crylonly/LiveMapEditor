# LiveMapEditor v0.9.4.2 Beta

适用于使用 Everest 的 Celeste。安装包清单声明 Everest **1.6662.0**。退出游戏后把 `LiveMapEditor-v0.9.4.2.zip` 放进 `Mods`，停用旧版，进图按 **F8**。

## 这一版包含什么

- 继承 v0.9.4 的保存行为。**Ctrl+S** 可写回安全可写的文件夹 Mod 地图，原版和 ZIP 地图进入另存为。
- **Ctrl+Shift+S** 可选择独立的 `.bin` 路径。首次覆盖保留原始备份，成功保存后保留撤销和重做历史，自动保存写入恢复点。
- 相较 v0.9.4.1 的现有 ZIP，v0.9.4.2 更新了模组清单、编辑器 DLL 和简体中文语言表。详细热修明细待维护者补充。
- 将用户修订的 17 条简体中文译文纳入默认语言表。游戏目录内的 `LiveMapEditor/Languages/zh-CN.tsv` 仍可覆盖默认译文。

## 实机验证状态

现有 v0.9.4 记录覆盖 Windows 下的文件夹地图写回、ZIP 与原版地图另存、首次备份、文件锁和只读失败、撤销及恢复点。v0.9.4.2 Beta 仍待用最终安装包复验进图和开关编辑器、语言与键位设置、三类地图保存、恢复以及导出地图在 Everest 和 Lönn 中的重新打开。复杂 Decal Registry、第三方环境控制器、独立 Distortion 对照以及自定义绘制仍待专项验证。其他平台和依赖组合的实机结论也待补充。

回退前先另存正在编辑的地图并退出游戏。上一已验证的基线安装包为 v0.9.4。

<a id="english"></a>
## English

Use Celeste with an Everest version that satisfies **1.6662.0**. Close Celeste, place `LiveMapEditor-v0.9.4.2.zip` in `Mods`, disable the older copy, and press **F8** in a room.

The Beta carries forward v0.9.4 save behavior. **Ctrl+S** writes back to eligible folder-mod maps and opens Save As for stock and ZIP-backed maps. **Ctrl+Shift+S** writes a standalone chapter. The first overwrite keeps the original backup, successful saves preserve undo and redo, and autosaves write recovery points. The packaged mod manifest, editor DLL, and Simplified Chinese language table changed since v0.9.4.1. A detailed hotfix list is pending.

The default Simplified Chinese table includes 17 revised translations. A local `LiveMapEditor/Languages/zh-CN.tsv` in the game installation continues to override the defaults.

Existing Windows evidence for v0.9.4 covers folder-mod writeback, Save As for stock and ZIP maps, backups, locked and read-only files, undo, and recovery. The final v0.9.4.2 package still needs in-game verification of startup and editor toggling, language and bindings, all three save paths, recovery, and reopening exports in Everest and Lönn. Complex Decal Registry setups, third-party environment controllers, isolated distortion comparisons, custom renderers, and additional platforms and mod combinations also remain pending.

To roll back, save your edits to a separate file, close Celeste, and restore the v0.9.4 package, the last verified baseline.
