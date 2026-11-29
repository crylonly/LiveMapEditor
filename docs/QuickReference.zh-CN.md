# LiveMapEditor v0.9.4 快捷键速查

[English](QuickReference.en.md) · [Mod 介绍](../README.md) · [完整手册](UserGuide.zh-CN.md)

## 目录

- [开图即用](#first)
- [完整快捷键表](#bindings)
- [状态提示](#status)

<a id="first"></a>
## 开图即用

- **F8** 进出，**P** 暂停或恢复，**Tab** 收起或恢复主界面，**G** 显隐网格。
- 点资源类别先切换，重复点击该类别打开完整库。点选素材，画布左键放置，右键退出放置。
- **Ctrl+Z / Ctrl+Y** 撤销与重做，**Ctrl+S** 在支持时写回原文件，**Ctrl+Shift+S** 另存为独立 .bin。
- 以下为发布默认绑定。进入 **Mod 选项 → LiveMapEditor** 的键盘配置修改 F8、Tab、M、F6、F10。F7、CapsLock 属于自定义配置。轮盘的中键短按还可通过对应设置开关控制。

<a id="bindings"></a>
## 完整快捷键表

| 操作 | 默认按键 | 鼠标操作 | 适用状态 | 是否可自定义 |
| --- | --- | --- | --- | --- |
| 编辑器开关 | F8 | Exit editor（退出） | 在房间内，文本未聚焦 | 是 |
| 收起 / 恢复主界面 | Tab | — | 编辑模式 | 是 |
| 暂停 / 运行 | P | 状态栏播放 / 暂停图标 | 编辑模式，正常输入焦点 | 否 |
| 网格显隐 | G | 顶栏 Grid | 编辑模式 | 否 |
| 章节地图聚焦 | M | 聚焦时可点 X 关闭 | 活动章节 | 是 |
| Decal 轮盘开关 | F6 | 中键短按 | Decal 类别，画布内有草稿或选中贴花 | 是 |
| 重叠对象选择 | F10 | 点候选，滚轮滚动 | 画布光标处至少两个候选 | 是 |
| 画布平移 | — | 中键拖过阈值 | 暂停或运行，从画布开始 | 否 |
| 画布缩放 | — | 画布内滚轮 | 暂停，缩放以光标为中心 | 否 |
| 8 像素吸附 | — | 顶栏 Toggle 8-pixel snap | Decal、Entity、Trigger | 否 |
| 选择 / 移动 | — | 左键单击，拖动选中对象 | Decal、Entity、Trigger 的 Select 状态 | 否 |
| 增减多选 | Shift | 按住后左键点击 | Decal、Entity、Trigger | 否 |
| 框选 / 累加 | Ctrl / Ctrl+Shift | 空处左拖，Ctrl 强制框选，Shift 累加 | Decal、Entity、Trigger，Tiles 用 Select | 否 |
| 复制 / 粘贴 | Ctrl+C / Ctrl+V | 对象粘贴对准画布 | Decal、Entity、Trigger 或砖块选区 | 否 |
| 剪切砖块 | Ctrl+X | 先框选区域 | Tiles 的 Select 选区 | 否 |
| 删除 | Delete | Decal Delete tool 可左点删，背景可点顶栏删除 | 对象、节点、砖块选区或当前背景，文本内只编辑文本 | 否 |
| 取消或退回 | Esc | 画布右键可结束放置、清除选取，或取消支持的拖动 | 先由当前输入、弹窗或手势处理 | 否 |
| 撤销 / 重做 | Ctrl+Z / Ctrl+Y | 顶栏 Undo / Redo | 当前章地图历史 | 否 |
| 保存 / 另存为 | Ctrl+S / Ctrl+Shift+S | 顶栏磁盘图标 | 当前地图编辑会话 | 共用可配置按键 |
| 重载房间 | Ctrl+R | Reload current room，地图 Reload | 键盘限 Entities 或 Triggers，地图按钮独立 | 否 |
| 砖块绘制 / 擦除 / 取样 | — | Brush/Erase 左点或左拖，Rect 左拖松手，Fill/Pick 左点 | FG/BG Tiles 当前工具 | 否 |
| 放置 Decal 或对象 | — | 点素材后左键落点，可连续放置 | Decal、Entity 或 Trigger 草稿 | 否 |
| Decal 快速变换 | — | 顶栏/轮盘 Flip X/Y，顶栏 Rotate 90° | 选中贴花或草稿 | 否 |
| Decal 缩放与旋转 | Shift（微调） | 拖角、边或顶部旋转手柄 | Transform Gizmo，Shift 旋转吸附 15° | 否 |
| 拉动 Property Gizmo | Shift（微调） | 拖着色手柄，松手提交 | 已绑定，角度 Shift 吸附 15° | 否 |
| 调整实体尺寸或节点 | — | 拖可用边角或节点，节点按钮 + / Del / Up / Dn | 实体或 Trigger 的定义允许 | 否 |
| 替换 Decal 纹理 | Enter / Esc | 悬停预览，点击提交 | 已有 Decal 选中，Replace 库已开 | 否 |
| 吸取 Decal / 场景颜色 | — | 各自吸管，再点场景 | Decal 工具栏 / 调色盘 | 否 |
| 轮盘数字调整 | Enter / Esc | 左右移动，点击提交，右键取消 | Alpha 或 Depth 调整，Depth 精确框需双击 | 否 |
| Depth 四档 | Shift / 无修饰键 / Ctrl / Ctrl+Shift | 横向位移，分别为 1 / 10 / 100 / 1000 每逻辑像素 | 轮盘和 Inspector | 否 |
| 数值微调 | Shift | 按住后横拖 | 常规数值及进度式数值，Depth 用上行规则 | 否 |
| 精确数值输入 | Enter / Esc | 普通数值单击，范围数值和 Depth 双击 | 未聚焦其他输入 | 否 |
| 会话 / Placement 还原 | Alt（可选） | 点击回转箭头 | 有基准，Alt 需可信 Placement 默认值 | 否 |
| 文本输入 | Enter / Ctrl+Enter / Esc | 点击输入框 | 单行 / 多行提交或取消，多行 Enter 换行 | 否 |
| 文本光标与删除 | Ctrl+A / ← / → / Home / End / Backspace / Delete | — | 选全文、移动光标、删除文字 | 否 |
| 打开素材库 / 关闭 | Esc（关闭） | 顶栏文件夹，二次点当前类别，X 关闭 | Esc 先清除库内文本焦点 | 否 |
| 快捷栏 / 素材筛选 | — | 点 Quick shelf、收藏/近期，滚轮浏览或横滚 | 当前类别，快捷栏可固定或停靠 | 否 |
| 预设管理 | Enter（提交） | Save selection，卡片 R 重命名，X 两次删除 | 选中单个支持对象，打开对应库 | 否 |
| 图层可见 / Solo | — | Layers 的眼睛和星形 | 编辑模式 | 否 |
| 章节地图平移或缩放 | — | 中键/右键拖动，滚轮缩放 | 地图聚焦画布 | 否 |
| 房间搜索与跳转 | Enter（搜索） | Next 查找，单击选中，双击传送 | 地图聚焦，传送需合法出生点 | 否 |
| 退出章节聚焦 | M / Esc | 点右上角 X | Esc 优先取消搜索输入，M 可重绑 | 仅 M |
| Variables 浮窗 | Esc（按焦点处理） | 工具栏波形打开，拖标题或右边缘，X 关闭 | 已打开窗口，Keep 保持显示 | 否 |
| 恢复点操作 | Esc（保留并关闭） | Restore、View points、Ignore 或 Discard → Confirm | 同一章节且发现有效恢复记录 | 否 |
| Docked 视口 | — | 顶栏 Fit / Crop 图标 | Docked。偏好随配置保存 | 否 |
| 复制完整坐标 | — | 悬停底栏坐标查看精度，点击复制 | 当前画布或已选对象 | 否 |
| Stylegrounds 导航与分组 | Shift 多选 | Resources 一体式导航，BG/FG、拖动插入或嵌入 | Stylegrounds | 否 |
| 切换素材排布或查看注释 | — | 网格 / 卡片 / 列表。Info 点开原文 | 素材库。各类分别记忆 | 否 |

<a id="status"></a>
## 状态提示

- **Unsaved changes**：仍需手动保存。
- **Reload / Waiting / Failed**：检查实体状态、玩家是否挡住或是否需要原生重载。详见[实体与 Trigger](UserGuide.zh-CN.md#objects)。
- **Mixed / Offset / Set value**：混合数值、按各自原值偏移、指定统一值。见 [Decal 批量编辑](UserGuide.zh-CN.md#decals)。
- **RO / Unavailable / Source changed**：变量只读、素材当前缺依赖、恢复点与源图不匹配。见[变量](UserGuide.zh-CN.md#variables)、[素材](UserGuide.zh-CN.md#materials)、[恢复](UserGuide.zh-CN.md#saving)。
