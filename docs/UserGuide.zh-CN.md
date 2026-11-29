# LiveMapEditor v0.9.4 使用手册

[English](UserGuide.en.md) · [Mod 介绍](../README.md) · [快捷键速查](QuickReference.zh-CN.md)

面向已经了解 Celeste 房间、Tiles、Decals、Entities、Triggers 和 Stylegrounds 的制图者。操作以 **v0.9.4** 为基线。Beta 的实机复验范围见[版本说明](Release-v0.9.4.2.md)。英文名称对应游戏内标签或鼠标悬停提示。

## 目录

1. [安装与快速入门](#start)
2. [工作区与界面](#workspace)
3. [选择、输入与相机](#basics)
4. [FG Tiles 与 BG Tiles](#tiles)
5. [FG Decals 与 BG Decals](#decals)
6. [径向轮盘](#radial)
7. [Stylegrounds](#styles)
8. [Entities 与 Triggers](#objects)
9. [Property Gizmo](#property-gizmo)
10. [Inspector 属性控件](#inspector)
11. [Environment 环境调整](#environment)
12. [Variables 运行时变量](#variables)
13. [素材管理](#materials)
14. [Minimap 与房间切换](#chapter)
15. [保存、导出与自动恢复](#saving)
16. [快捷键完整参考](#keys)
17. [实际制图示例](#examples)
18. [故障排查](#troubleshooting)
19. [限制与兼容性](#compatibility)

<a id="start"></a>
## 1. 安装与快速入门

1. 使用安装了 **Everest 1.6662.0 或满足该依赖的版本**的 Celeste。v0.9.4 的保存流程使用 Celeste 1.4.0.0-fna 与 Everest 6696 验证。关闭游戏，把 Release ZIP 放入当前 Celeste 安装目录的 **Mods**，保留 ZIP 结构，并确认只启用一份 LiveMapEditor。需要编辑的自定义地图及其资源包、Helper 也应正常加载。**AuspiciousHelper** 用于 Channel 面板，**Lönn** 可独立安装用于后续编辑。
2. 进入实际房间，等过渡或重生结束。按默认 **F8** 进入编辑器，再按一次或点工具栏末端的 **Exit editor** 退出。首次使用可用顶栏右侧边栏图标打开 **Resources**（资源）与 **Inspector**（检查器）。编辑器打开时世界暂停，按 **P** 或点底栏播放图标恢复，再按一次暂停。
3. 在 Resources 点 **FG Decals**（前景贴花）切换类别，再点当前类别打开完整素材库，也可点顶栏文件夹图标。选择一张缩略图，把光标移到画布，左键放置，右键或 **Esc** 退出连续放置。左键选中刚放的贴花，拖动它，或在 Inspector 改 **Rotation**、**Color** 或 **Alpha**。用 **Ctrl+Z** 撤销、**Ctrl+Y** 重做。
4. 用工具栏的磁盘图标或 **Ctrl+S** 保存。按 **Ctrl+Shift+S** 可为 Lönn 选择独立的 .bin。参见[保存与恢复](#saving)。

<a id="workspace"></a>
## 2. 工作区与界面

| 区域 | 实际操作 |
| --- | --- |
| 顶部左侧 | **Save map**（保存地图）、**Undo**、**Redo**、**Grid**（网格）、**Browse current category**（文件夹，浏览当前类别）、**Quick shelf**（快捷素材栏）。后面是当前类别的工具。 |
| 顶部右侧 | **Layers** 打开显隐与 Solo，灯光图标打开 **Environment**，波形图标打开 **Runtime variables**，随后是布局、左右面板开关和退出。 |
| Resources | 按顺序选择 FG/BG Tiles、FG/BG Decals、Stylegrounds、Entities、Triggers。点击其他类别先切换，重复点击当前类别打开完整库。侧栏可显示当前素材或背景列表。 |
| Inspector | 显示放置草稿或当前对象的字段，搜索和折叠分组可缩短列表。对象名称旁的文件夹定位图标是 **Locate in asset library**。 |
| 底部 | **Quick shelf** 可停靠或浮在底部，浏览收藏和近期。状态栏显示坐标、砖格、缩放、暂停状态、图层操作、未导出编辑和原生实例待更新状态，右端可暂停或继续。 |

顶栏的工作区图标切换 **Docked**（停靠）与 **Overlay**（叠加）。Docked 下用旁边的 **Fit / Crop** 图标切换画面。Fit 等比显示完整原生画面，空间不足时允许黑边。Crop 保持原来的显示比例，将面板以外的部分裁剪。切换后保持画布中心和相机缩放。Overlay 侧栏叠盖边缘，Fit/Crop 偏好留到下次 Docked。左右侧栏可分别启闭与 **Pin**（固定），窄窗口可临时使用浮动侧栏，扩大后恢复固定偏好。默认 **Tab** 临时收起主界面并保留原工作区设置。

素材有快捷栏、**Floating browser**（浮动浏览器）和 **Full library**（完整素材库）三种形态。顶栏文件夹默认打开浮动浏览器，库内可以切换形态，替换模式提供浮动与完整两种图库。Variables、小地图焦点、Environment 等浮层打开时保持画布投影，命中相应浮层的鼠标由窗口接收。悬停图标看 Tooltip（提示）。**Mod Options → LiveMapEditor** 可关闭 **UI Animations**，或修改 **UI Animation Speed**（100 为默认速度，25–300）。动画调整界面呈现，不延迟地图编辑或坐标。提示在短时悬停后出现。若图标因窄窗口拥挤，优先展开所需面板或收起另一侧。

<a id="basics"></a>
## 3. 选择、输入与相机

- 在画布左键选中 Decal、Entity 或 Trigger。按住 **Shift** 点击可增减选择，空处左拖框选，**Ctrl+左拖**强制框选，**Ctrl+Shift+左拖**累加框选。选中后拖动即可移动。重复点击重叠位置可轮换对象，默认 **F10** 在光标处至少有两个可用候选时打开候选列表，可点选并切换到其类别。
- **中键按住拖动**，越过阈值就开始平移。暂停和运行均可拖，运行时松开后恢复游戏相机跟随。**中键短按**及默认 **F6** 用于[轮盘](#radial)。暂停时将光标放在画布上滚轮缩放，缩放以光标为锚点。游戏运行时主要沿用原生镜头，暂停以使用持续的编辑缩放。库、面板或聚焦地图里的滚轮按所在窗口作用。
- 底栏 **World** 来自画布光标、单选对象的地图锚点或多选中心，图标标出来源。**Screen** 是同一点在 320×180 原生画面中的逻辑位置，画面外的对象允许越界数字。黑边和面板不会报告光标坐标。悬停看完整精度，点击复制。读数和吸附分开。
- **G** 切换 8×8 网格的可见性。Decal、Entity 与 Trigger 的 8 像素吸附另由各类别工具栏的 **Toggle 8-pixel snap** 控制，关闭可按像素放置。砖块工具始终以原生格为单位。
- **Ctrl+C / Ctrl+V** 复制和粘贴当前类别的选区或对象。对象粘贴时光标须位于画布，砖块还有选区位置回退。**Delete** 删除，**Ctrl+Z / Ctrl+Y** 跨类别撤销和重做。**Esc** 优先取消正在操作的字段、弹层或手势，然后处理当前工具的放置或选择。
- 暂停时可编辑地图和变量，玩家停止响应玩法输入。运行时可操控 Madeline 来测试碰撞、触发器和动画。输入框会接管相应按键，在文本中按 **Delete** 不会删除地图对象。风、粒子、触发器和 Helper 的更新仍遵循原生逻辑。

<a id="tiles"></a>
## 4. FG Tiles 与 BG Tiles

在 Resources 选择 **FG Tiles** 或 **BG Tiles**，重复点击当前类别或点文件夹打开 **Tileset library**（砖库）。素材来自地图正在使用的前景、背景 Tileset XML 与已加载贴图，可查看完整贴图、Tile ID 和名称。库内支持 FG/BG 切换、收藏、近期及缩略图大小。地图需要的自定义 XML 和贴图须能由 Everest 加载。

| 工具 | 画布操作 |
| --- | --- |
| **Brush**（笔刷） | 左键画一格或连续拖刷，跨格时补齐路径。 |
| **Erase**（橡皮擦） | 单击或拖过需清空的砖格。 |
| **Rect**（矩形） | 左拖确定范围，松手填入所选砖块。 |
| **Fill**（洪水填充） | 左键填充四方向相连且 Tile ID 相同的区域。 |
| **Pick**（吸管） | 从当前砖层点击一个有对应素材的砖。 |
| **Select**（选区） | 框选后 **Ctrl+C** 复制、**Ctrl+X** 剪切、**Ctrl+V** 粘贴、**Delete** 清除，**Esc** 或画布右键取消选区。 |

选区受当前房间边界约束，跨 FG/BG 粘贴时仅使用目标 Tileset 能识别的 ID。刷子一次手势、矩形和一次粘贴各记一步历史。自动拼接使用原生 Autotiler，自定义规则随地图生效，重载后随机变体可重新分配。FG 会更新原生碰撞和遮光，BG 用于背景。若空格与玩家碰撞盒重叠，新增前景砖会跳过该格，先移开玩家再补。隐藏 FG 仅改变编辑画面，碰撞仍有效。

<a id="decals"></a>
## 5. FG Decals 与 BG Decals

1. **素材及放置**。选类别后浏览目录、搜索路径、点击缩略图。目录折叠和缩略图列表各自滚动。静态和可识别的动画 Decal 以素材为单位浏览。**Pin open** 让库在选中后保持展开。选中素材产生 **Placement preview**（放置草稿），图层、缩放、角度、颜色、Alpha 和 Depth 可在落点前调整。画布左键可连续放置，右键或 Esc 返回 **Select**。每次落点是一个地图操作，草稿本身不进入地图历史。
2. **选择与变换**。单击、Shift 多选或框选。场景 **Transform Gizmo**（变换框）内部移动，四角等比缩放，四边中点单轴缩放，上方手柄旋转。缩放时 Shift 微调，旋转时吸附 15°。不同旋转的多选如果单轴缩放会造成剪切，改用角手柄。顶栏用 **Flip horizontally / vertically** 翻转，**Rotate 90° clockwise** 顺时针转 90°。**Delete tool** 左键删对象，点到已选对象可删除整组选择。
3. **颜色与透明度**。点色块打开色相环、饱和度/明度三角及纵向 Alpha 条。Color 可输入六位 **RRGGBB**（保留原 Alpha）或八位 **RRGGBBAA**（含 Alpha），调色盘的 RGB 接受三个 0–255 数值。Alpha 精确输入为 0–100 的整数百分比。0 完全透明，100 完全不透明。颜色吸管按游戏最终画面取 RGB 并保留 Alpha，一段连续取色合为一步撤销。
4. **深度与图层**。Depth 越小越靠前，未被素材规则覆盖时 FG 默认 −10500，BG 默认 9000。可用有符号 32 位整数，并可把前景/背景归属与数值深度分别调整。所选对象或放置草稿可在 Inspector 改 **Layer**，切换左侧 FG/BG 分类是切换编辑目标。导出采用 Everest 的原生 depth 字段。见[轮盘四档规则](#radial)。
5. **批量属性**。多选时 **Mixed** 表示这项值不一致。**Offset** 在各对象原值上增减，适合保持 X、Y 间距。**Set value** 把当前字段设为统一值，给 X、Y 设同一绝对值会使对应坐标重合。颜色、Alpha、Depth、图层等修改只作用于所选对象及当前字段，一次提交为一步历史。相对 Alpha 精确输入按百分点增减，范围 −100～100。Scale Y 旁的链条可联动缩放比例。
6. **替换与吸管**。选中已放置贴花后点 **Replace selected decal textures**。悬停候选观察实时替换，点击或 Enter 确认，Esc 取消。保留其他对象属性。**Locate in asset library** 只定位素材。普通装饰素材挑选用库和定位，Decal 工具栏实际提供 **Pick decal and attributes**（超级吸管），从画布拾取素材和可复用属性成为放置草稿，调色盘另有仅取 RGB 的吸管。
7. **显隐与兼容**。在 **Layers** 用眼睛隐藏，星形 **Solo** 单看一类。隐藏的贴花图层停止参与编辑。结束 Solo 恢复此前显隐，**Show all layers** 用于恢复可见性。复杂 Decal Registry、完全自绘和特殊命中区须在目标依赖下实测。带 Alpha 的导出用 RRGGBBAA，对已测试 Everest 上的相同透明混合，保留 LiveMapEditor 进行复核。

以下两张为 v0.8.2 实机画面，参考场景手柄和替换预览。

<a id="radial"></a>
## 6. 径向轮盘

在 Decal 类别中选中对象或持有放置草稿，把光标移到画布。默认 **F6** 或中键短按开关，移动超过阈值的中键手势是平移。轮盘打开时，放置草稿固定在呼出位置。已放置对象在原来位置预览调整，提交后才形成对应历史。

| 选项 | 用途 |
| --- | --- |
| **Scale / Rotation** | 调出场景缩放或旋转手柄，用拖动预览。Shift 缩放微调，旋转按 15° 吸附。 |
| **Flip X / Flip Y** | 立即水平或垂直翻转。 |
| **Color** | 打开共享调色盘，包括色相环、三角色板、纵向 Alpha 和画面取色。 |
| **Alpha / Depth** | 左右移动鼠标调整。Alpha 支持 Shift 微调，Depth 依照下表按位移累计。可点击画布或 Enter 提交当前数值。 |
| **Reset** | 草稿回到所选素材或吸取时的初始草稿，已放置对象恢复其位置、旋转与缩放基准。 |

| Depth 修饰键 | 每逻辑像素变化 |
| --- | ---: |
| **Shift** | 1 |
| 无 | 10 |
| **Ctrl** | 100 |
| **Ctrl+Shift** | 1000 |

可在拖动中换档，静止换档不会跳值。轮盘进入 Depth 调整后双击顶部数值框，或双击 Inspector 的 Depth 值，输入整数并 Enter 确认。Esc 或右键用于取消轮盘内尚未提交的调整。普通草稿调整可继续用于连续放置，关闭轮盘不等于落点。

<a id="styles"></a>
## 7. Stylegrounds

1. 进入 **Stylegrounds**（背景效果），Resources 顶部切成一体式横向图标导航。青色图标和短线表示当前类别，悬停显示类别名。从背景树上方用 **BG / FG** 切换层。再次点击当前类别或用文件夹打开库。按来源、贴图和 Placement 查找 Parallax 或已加载 Helper 的背景。点素材后立即添加到当前章级列表。插件可以限制允用的 FG/BG。
2. 在左侧列表选中条目。顶部 **Duplicate styleground** 复制，**Delete styleground** 删除，也可按 Delete。**Move earlier / Move later** 或拖动列表重排同层、同组兄弟条目。**Move to other layer** 迁移前后景，遵循插件限制。眼睛临时切换单条背景预览。
3. Inspector 支持原生字段和可识别的 Helper 元数据。原生 Parallax 的 Alpha 用同一行进度式数值框拖动，双击输入百分比。房间与 Flag 条件使用原生 **only / exclude / flag / notflag**。短暂需要观察 Flag 效果时可用 [Variables](#variables)，要写进地图则编辑背景条件本身。
4. **Apply** 是 Lönn 的原生分组。用 **New Apply group** 新建，在 Inspector 的 **_name** 改名，并编辑分组共享字段。Shift 增减选择，用 **Group selected siblings** 把连续的同层级项编组。拖到某组中部表示嵌入，拖到行顶部表示插入，拖到列表空白处表示移到顶层末尾。用 **Move out of group** 移出普通条目。解散带共享字段的组会被拒绝，可先明确移动其子项并复核继承结果。搜索保留匹配项的父级，清除后返回原折叠状态。分组可复制、删除、排序、临时显隐或 Solo。
5. 嵌套 Apply 在 .bin 里保留原生结构和名称。当前 Everest 原生加载器只展开一层，启用 LiveMapEditor 时会将嵌套层级投影为可用的原生背景实例。需要在禁用编辑器后播放的地图，应在 Lönn 或编辑器中将组理为单层并检查继承和绘制顺序。
6. 原生 Parallax 的可变字段通常直接更新。依赖重新解析的背景在确认后局部重建，粒子、随机状态和相位可能重置。暂停世界可观察静态结果，恢复后看动画和房间条件。列表的 **Conditions off** 表示条件未满足，**Eligible** 表示符合条件但原生实例尚未显示，**Visible** 表示正在显示。检查当前房间、Flag、层归属和编辑器显隐。ExtendedVariantMode 前景效果透明度为 0 时，Stylegrounds 类别有编辑预览补偿，切换类别后的效果仍依照真实设置。

<a id="objects"></a>
## 8. Entities 与 Triggers

- 从相应类别的素材库按 Helper 或名称浏览，选择具体 **Placement**（预置实例）后在画布左键放置。右键或 Esc 结束放置。**Select objects** 返回选择。对象属性由已加载的 Lönn 定义和实际地图字段共同提供。
- 选中后拖动对象。仅支持定义允许的尺寸轴，可从四边或四角调整，固定对侧。也可改 x、y、width、height。Shift 增减选择、框选后可整体移动、复制、粘贴及删除。Inspector 以主选对象提供字段。常规字段提交可应用于同类、同层的已选对象，不同类型不共享这些字段修改。
- 点击场景节点并拖动，或输入其坐标。Inspector 节点行按可用状态提供 **+ / Del / Up / Dn**（新增、删除、重排）并受节点数量限制。删除键优先删除当前选中的节点。移动主实体保持未移动节点的地图坐标，复制粘贴副本时则保留节点相对于主实体的位置关系。
- 从 **v0.9.1** 起，插件预览明确绘出封闭边界时，拖动区域可平移全部顶点，拖动手柄可移动单一顶点。按住 Alt 点击边来插入顶点。Inspector 仍可精确输入顶点坐标。普通开放路径沿用原来的独立节点操作。
- 在 **Triggers** 查看触发范围和节点，恢复游戏后用角色实际进入触发区域。编辑轮廓只说明编辑位置或大小，原生触发与执行条件仍由当前地图决定。
- 释放拖动或提交字段后，支持的实例会原位更新或局部重建。**Native instance** 表示原生实例存在。待重载、等待玩家移开和实例更新失败属于不同状态。遇到 **Reset room to apply**，使用顶栏 **Reload current room**、当前实体/触发器类别的 **Ctrl+R** 或小地图 **Reload**。个别跨房间全局实例需重新进入章节。暂停便于摆放，按 P 运行后再观察运动、碰撞、触发器及附属实例。

<a id="property-gizmo"></a>
## 9. Property Gizmo

**Property Gizmo**（属性操纵器）把已有数值字段映射到画布手柄。单选 Entity 或 Trigger，在相容数值旁点斜箭头。选择 **Radius**（半径）、**Angle**（角度）、**Rectangle**（宽和高）或 **Vector**（二维向量）。矩形与向量还须选择一个不同的数值字段。同类型可同时有多条按主属性区分的绑定。

每条绑定在 Inspector 和场景使用一致的颜色。相同半径可从不同方向拉动各自手柄，悬停手柄或属性旁的图标会突出对应项。拖动只修改该绑定的字段，释放合为一个 Undo。Esc 或右键取消手势。Shift 微调距离，角度按 15° 吸附。点击已绑定的形状图标，用 **Hide / Show**、**Remove binding** 或改形状来管理。**Advanced** 可设每字段单位等于多少像素或度，以及反向，弧度到度可用约 57.29578。绑定保存在编辑器设置中，按对象类型复用，不会新增地图字段。

**InvisibleLight 示例**。安装加载 DBBHelper，单选 **DBBHelper/InvisibleLight**。必要时用 Inspector 搜索依次找到 **bloomRadius**、**startFade**、**endFade**。分别点数值旁的图标，三次选择 **Radius**。清空搜索，确认三颗对应颜色的手柄都出现。可先设成相同合法值，分别拖动手柄后观察对应字段、灯光变化和撤销。绑定只是用户选择的可视映射，由 Helper 自身解释字段，实时效果也受其初始化和运行逻辑影响。

<a id="inspector"></a>
## 10. Inspector 属性控件

| 控件 | 操作 |
| --- | --- |
| 数值 | 无明显范围的常规数值可拖动，单击精确输入，有可靠范围的进度式数值框和 Depth 双击进入精确输入。Shift 微调。浮点显示经过简化，编辑时保留更多精度。 |
| 布尔与选项 | 真正的布尔字段点击开关。选项值点开列表，必要时滚动后选取。由插件声明为自由文本的字段按文本编辑。 |
| 文本与颜色 | Enter 提交单行，Ctrl+Enter 提交多行，Esc 取消。色块打开调色盘，可用展示的 HEX、RGB 或 Alpha 控件。 |
| 搜索和分组 | 用名称筛选属性，点击分组标题折叠/展开。搜索匹配的分组在搜索中打开。Property Gizmo 的 **Advanced** 默认收起。 |
| 恢复基准 | 回转箭头恢复本次编辑的基准值。Entity、Trigger 或 Styleground 字段有可信 Placement 默认值时，Alt+点击回转箭头使用该默认值。 |
| Helper 字段 | 常见数值、布尔、选项、颜色、多行和原始标量可依定义编辑。复合值若只提供原始文本，要遵循 Helper 的实际格式。现有未知字段随地图数据保留。 |

<a id="environment"></a>
## 11. Environment 环境调整

从顶栏灯光图标打开 **Environment · chapter preview**。调整 **Darkness**（黑暗强度）、**Bloom base**、**Bloom strength**，搜索并选择 **Color Grade**。Darkness 和 Bloom Base 为百分比范围控件，Bloom Strength 为非负数值。**Light / Bloom / Grade / Distort** 可单独开关对应预览效果，方便观察叠加后的实际画面。

| 操作 | 实际作用 |
| --- | --- |
| Preview（窗口打开时） | 暂时用草稿呈现画面。 |
| **Apply** | 提交支持的章节默认值，写入撤销历史并关闭。之后可通过保存或另存为写入地图。 |
| **Reset** | 恢复打开窗口时的已应用章节配置，缺省项跟随运行值，重新开启四个预览效果。 |
| **Cancel / Esc / 点击外部** | 放弃草稿并关闭，正在输入时 Esc 优先取消输入。已经 Apply 的修改用 Undo 撤销。 |

应用后导出的项目为原生 **DarknessAlpha、BloomBase、BloomStrength、ColorGrade**，四个效果开关仅用于预览。Chapter 默认值会受到 Room 逻辑、Trigger、Event 及第三方控制器覆盖。如在一个房间看对了效果，建议恢复运行并换房复核。Distortion 可以挪动画面中的像素，网格仍对准扭曲前的世界坐标。

<a id="variables"></a>
## 12. Variables 运行时变量

点顶栏 **Runtime variables** 打开。拖动标题栏移动，拖右边缘调宽，点叉关闭。标题栏 Pin 是 **Keep**，可在 Tab 收纳或离开编辑模式后继续留在游戏中。行尾 **Pin** 将单条变量置顶，**Watch** 监控手动输入的名称，不改变上方搜索词。变量观察记录属于本次运行，面板宽度保存在本地设置。

- **Session Flags**：列表显示当前 Session 已观察或手动监控的名称，点击 **True / False** 切换，变 False 后仍可留在观察列表。搜索会继续过滤被固定的行。
- **AUSP Channels**：需加载兼容的 AuspiciousHelper。点击可写数值，输入有限数并 Enter。监控未知名称后，可为合法、可写的 Channel 设初值。$ 类接受 0/1，# 类接受 32 位整数，? 类按单精度范围处理。**RO** 为只读，部分内部/计算型 Channel 与 Flag 的 @ 别名由 Helper 控制。
- 窗口在暂停与运行时都可使用。运行逻辑可再次写入刚改的值。手动调试变量改变的是当前运行状态，地图导出与 Undo 保存的是地图编辑，需要可复现的初值时应编辑地图中负责初始化的对象或条件。

<a id="materials"></a>
## 13. 素材管理

- 库底部的 **Thumbnail grid / Compact cards / Text list** 改变素材排布，各分类分别记忆。Triggers 和 Stylegrounds 默认紧凑卡片。窗口形态仍由另一组 **Quick shelf / Floating browser / Full library** 控制。
- 有原生说明的条目显示 **Info**。悬停看摘要，点开后在库底部滚动阅读完整原文。切换排布时说明保留。Inspector 的字段名可悬停读取已提供的属性说明。说明来自已加载 Lönn 插件的语言文件或可读取的字段元数据。
- **Browse** 是当前类别的素材。贴花库按路径分目录，砖库按 Tile ID 和名称，Entity、Trigger、Styleground 支持来源筛选和具体 Placement。滚轮浏览，库内加减按钮可调整支持的缩略图尺寸。不同图库形态共享当前类别的选择与浏览上下文。
- 素材卡片右上角的 **+ / ★** 加入或取消 **Favorites**（收藏）。**Recent**（最近使用）记录真正放置、绘制、添加或完成使用的素材，单纯浏览不会计入。Entity、Trigger 与 Styleground 收藏对应具体 Placement，前景砖与背景砖分开。
- 选中一个 Decal、Entity、Trigger 或当前 Styleground，在对应库点 **Save selection**。输入名称按 Enter。**Presets**（预设）卡片点击后重新使用，小按钮 **R** 重命名，连续点击两次 **X** 删除。对象预设保留字段、原生类型、尺寸和相对节点，使用时生成新 ID。已有复用属性与原生依赖随结果保留。
- Inspector 文件夹定位图标按当前素材打开库并高亮原始条目。第三方素材缺失会使部分收藏或预设显示 **Unavailable**，恢复原 Helper 和资源后可重新解析。本地收藏、近期和预设保存在 Everest 当前设置目录中的 **LiveMapEditor-materials.jsonl**。

<a id="chapter"></a>
## 14. Minimap 与房间切换

常驻 **Minimap**（小地图）显示房间地形、当前房间和玩家位置，反映尚未导出的地图编辑。角落小地图不吃鼠标。默认 **M** 进入或退出聚焦，Esc 或关闭按钮也可退出。聚焦时中键或右键平移、滚轮以光标为中心缩放。**Search rooms** 输入房间名，Enter 或 **Next** 定位匹配项。**Locate** 定位当前房间，**Overview** 回到全览。

单击选中房间。双击可进入有合法出生点的目标房间。**Reload** 原生重载当前房间以应用待生效修改。房间跳转和重载沿用当前 Session 并保留同一章中未导出的编辑及撤销历史，房间初始化逻辑仍可能更新状态。**Show mini / Hide mini、Corner、Size、Alpha** 调整常驻显示。章节视图只读，可用于导航，房间增删、改名、移动与改尺寸应交由 Lönn。

<a id="saving"></a>
## 15. 保存、导出与自动恢复

1. **保存**（**Ctrl+S**）将整章写回 Everest 从文件夹 Mod 加载的原始 .bin。原版地图、已挂载的 ZIP、未能确认来源的地图，以及发生外部修改或无法写入的文件，会显示原因并打开**另存为**。Everest 会保持 ZIP 归档打开，以供后续读取资源。
2. **另存为**（**Ctrl+Shift+S**）默认建议保存到当前游戏安装目录的 **LiveMapEditor Exports**。可输入含文件名的完整 .bin 路径，或相对于该目录的路径。目标已存在时，需要再点**覆盖**确认。另存为保留原地图绑定，下次**保存**仍指向原地图。两项命令都在工具栏的磁盘图标下，可在**设置 → 快捷键**调整共享的按键。写回原文件后 Everest 可能重载章节，重新打开编辑器可继续使用原有历史。
3. 首次覆盖前，编辑器把目标文件的原始字节备份到同目录的 **.lme-original.bak**，以后保存会保留这份备份。编辑器先写入并验证临时文件，再替换目标。写入成功后更新未保存标记，保留撤销和重做。写入失败时保留编辑和恢复点。
4. 保存的 .bin 保留未编辑房间、原生章节结构和未知字段。可在 Lönn 中打开，所需 Helper 和资源依旧随地图配置。使用嵌套 Apply 时参见[原生加载限制](#styles)。同一游戏进程内，重新进入编辑器、死亡及章内切房可保留编辑和历史。
5. **自动保存**只在 Everest 的 Saves 目录下写入 **LiveMapEditor Recovery** 恢复点。意外退出后，进入同一章节并打开编辑器，可用**恢复**或**查看恢复点**。**忽略**或 Esc 保留快照，**丢弃**需要二次确认。仅兼容的恢复点可应用，恢复会带回地图编辑。成功手动保存后，已涵盖的恢复点不再作为未保存修改提示。

| 数据 | 例子 | 归属 |
| --- | --- | --- |
| 地图持久化 | 砖层、Decal、Entity/Trigger/Node、Styleground、已 Apply 的章节值 | 地图历史和导出的 .bin |
| 编辑器本地配置 | 键位、布局、Gizmo 绑定、收藏、近期、预设 | Everest 设置及编辑器素材文件 |
| 游戏运行时 | Flag、Channel、实例临时位置、当前触发状态 | 当前游戏 Session 及 Helper 原有状态 |
| 临时预览 | 未落点的 Decal 草稿、替换候选、Environment 草稿和效果开关、显隐与 Solo | 当前编辑操作，确认后的地图改动才进入历史 |

<a id="keys"></a>
## 16. 快捷键完整参考

见[快捷键完整表](QuickReference.zh-CN.md#bindings)，涵盖全局、相机、对象、Tiles、Decal、轮盘、Gizmo、素材库、小地图、数字控件和弹窗。**F8、Tab、M、F6、F10** 是发布默认配置，能在 Everest Mod 选项的 LiveMapEditor 键位项修改。F7、CapsLock 等只在已经这样映射的用户配置中生效。

<a id="examples"></a>
## 17. 实际制图示例

1. **用贴花布置墙面。** 选 BG Decals，找一张壁面素材，先在草稿改 Alpha 再连续放三张。退出放置，框选后用 Offset 统一偏移 Y，选一张替换纹理。预期三个落点各有历史，批量偏移只记一步，替换保留缩放和颜色。要遮住玩家时用 Depth 与实际画面复核，不只看 FG/BG 名称。
2. **给 InvisibleLight 调三个半径。** 按[属性操纵器](#property-gizmo)逐项绑定，给三个字段设相同合法数字，拖动两次不同颜色的手柄，再撤销最后一次。预期三条轮廓共享中心，独立移动且只有最后改动回退。该示例依赖 DBBHelper。
3. **建立氛围。** 加一个背景 Parallax，为特定房间设置 only，打开 Environment 调 Darkness、Bloom 和 Color Grade。先 Cancel 比较当前场景，再重调并 Apply。恢复运行、切到另一房间查看条件及覆盖，最后导出。预期背景只在条件匹配时显示，章节值可用 Undo 撤销。
4. **测试 Flag 或 Channel 驱动。** 找一个已配置条件的背景或对象，在 Variables 用 Watch 添加其名称并 Pin，切换 Flag 或输入可写 Channel。预期相关逻辑在其实际更新时生效。若暂停时只看到变量变化，按 P 运行。用真实初始化逻辑保证下次加载时可复现。
5. **测试实体行为。** 在 Entities 选 Zip Mover，放置后先调主实体，再单拖一个节点。运行并让 Madeline 实际触发它。预期未拖动的节点保持位置。若出现需要重载，先保存测试状态，再 Ctrl+R 重载当前房间，复核运行结果。
6. **跨房间导出。** 在 A 房修改砖块，在小地图双击进入 B 房并放 Decal，回 A 用 Undo/Redo 验证跨房历史。Ctrl+Shift+S 另存为，Lönn 打开独立 .bin 检查两个房间。若需要关闭编辑器测试地图，使用 Everest 与原依赖重新加载这一份导出。

<a id="troubleshooting"></a>
## 18. 故障排查

| 现象 | 处理 |
| --- | --- |
| F8 无响应或冲突 | 确认 Mod 已加载、当前在房间、窗口有焦点且未在文本输入或控制台中。检查 Everest Mod 选项中的实际绑定，给冲突命令改键。 |
| 点不到对象或格子 | 先关覆盖画布的弹层，查类别、显隐与 Solo。重叠对象用 F10。输入框内先 Esc 或确认。当房间效果扭曲画面时参考未扭曲的网格。 |
| 找不到素材 | 核对搜索、来源、Favorites/Recent 筛选与当前 FG/BG。重新启用原资源包或 Helper。未知插件 API 可导致缩略图或字段回退，查看 Everest 日志。 |
| 实体框动了，画面没动 | 看底栏状态。等待玩家移开、等待生效、需重载和更新失败分别处理。待重载用 Ctrl+R 或 Reload，跨房间全局实例可能需要重新进入章节。 |
| 环境效果被覆盖 | 区分预览、已 Apply 的章节值与运行时值。检查 Room、Trigger、Flag、Helper 和玩家 Variant，在实际目标房间验证。 |
| 游戏被边栏挤压或遮住 | 切换 Docked/Overlay、收起某一边或 Tab 临时收纳。Docked 固定侧栏会影响可见范围，Overlay 则覆盖边缘。窄窗可临时使用浮动面板。 |
| Ctrl+S 未能写回源文件 | 查看另存为窗口里的原因，选择可写的 .bin 路径。遇到外部修改冲突时，先保留两个版本再比对。 |
| 崩溃或误关 | 回同一章节进入编辑器，检查恢复窗口，先保留兼容恢复点，恢复后手动导出。若尚未生成有效快照，从上次导出继续。 |
| 需要安全回退 | 先另存为并退出游戏，再将 Mods 中的 Beta 替换为 v0.9.4 基线包。若要恢复被覆盖的地图，先保留编辑后的文件，再将对应的 .lme-original.bak 复制回原 .bin 路径。 |

<a id="compatibility"></a>
## 19. 限制与兼容性

- **当前支持**：房间内 FG/BG Tiles、Decals、Entities、Triggers 和章级 Stylegrounds，原生地图导出、章节导航和运行时调试。房间结构、独立 Scenery/Object Tiles 编辑、命令面板及组合预设不在本版范围内。
- **实机验证**：v0.8.4 的验收记录中，原版与 FarShore N-03 均覆盖中键平移和轮盘，FarShore 覆盖 DBBHelper 1.1.3 三半径和键位保留，原版覆盖窗体输入、GPU 深度遮挡、颜色取样和恢复。实际用 Lönn 图形界面打开环境导出，并用禁用 LiveMapEditor 的 Everest 重载环境、恢复与对象测试地图。测试结论适用于验证过的地图与依赖组合。
- **部分兼容**：Lönn Placement、常见字段和部分绘制定义可解析。复杂自绘、Lua 扩展语法、Love2D 环境、完整地图上下文或未移植模块可能触发回退。特殊实体原生生命周期、第三方 Decal Registry 和 Variant 效果依具体依赖。使用 Everest 才能读取自定义 Decal Depth，复刻透明混合应保留本 Mod 并在目标环境验证。
- **待专项验证**：复杂 Decal Registry、第三方环境控制器、Distortion 独立画面对照、源地图版本冲突、极窄面板内超长 Helper 名称和绕过原生 GameplayRenderer 的草稿深度。
