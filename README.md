# LiveMapEditor v0.9.4.2 Beta

[English](README.en.md) · [使用手册](docs/UserGuide.zh-CN.md) · [快捷键速查](docs/QuickReference.zh-CN.md) · [版本说明](docs/Release-v0.9.4.2.md)

LiveMapEditor 是 Celeste 的 Everest 模组。你可以在游戏运行时编辑当前关卡，直接查看碰撞、灯光和背景效果，再把整章另存为标准地图供 Lönn 继续编辑。

<!-- 演示截图位置。收到用户提供的图片后，在此插入图片及替代文字。 -->

## 主要功能

- 绘制前景与背景砖块，使用原生 Autotiler。放置、变换和批量编辑贴花。
- 编辑实体、触发器及其节点和属性，使用属性 Gizmo 调整数值。
- 编辑前景与背景 Stylegrounds，预览灯光、Bloom 和色彩分级，查看 Session Flag 和可选的 AuspiciousHelper Channel。
- 使用素材库、收藏和预设。通过小地图切换房间，跨图层撤销与重做，并从自动保存恢复。

## 安装与上手

1. 为 Celeste 安装 **Everest 1.6662.0** 或满足该依赖的版本。退出游戏，将发布页的 LiveMapEditor ZIP 原样放进 `Mods`，只启用一个版本。自定义地图仍需其原有的 Helper 和资源包。
2. 进入关卡，按 **F8** 打开编辑器。例如，点击 **FG Decals**，再点一次打开素材库。选中素材后在视口左键放置，右键或 **Esc** 返回选择。
3. **P** 暂停或恢复游戏，**Tab** 隐藏或显示面板。中键拖动平移，滚轮缩放，**Ctrl+Z / Ctrl+Y** 撤销与重做。可以在 Everest 的模组选项里改键。
4. **Ctrl+S** 可写回安全可写的文件夹 Mod 地图。原版或 ZIP 地图转入另存为。**Ctrl+Shift+S** 直接另存整章 `.bin`，默认目录为 `LiveMapEditor Exports`。首次覆盖时会保留 `.lme-original.bak`。

## 已知限制

- 复杂 Lönn 绘制回调或 Lua 扩展语法可能触发通用预览。有些实体和特效需要重载房间才能应用编辑。
- 章节结构、房间增删和尺寸调整使用 Lönn。导出的地图仍依赖原有 Helper 和资源。
- Beta 安装包的实机复验范围见[版本说明](docs/Release-v0.9.4.2.md)。

项目采用 [MIT 协议](LICENSE)。随附资源沿用各自的[第三方许可](THIRD-PARTY-NOTICES.md)。
