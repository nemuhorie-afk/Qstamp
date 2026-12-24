# Qstamp 更新记录

## [v3.1.3](https://github.com/nemuhorie-afk/Qstamp/releases/tag/v3.1.3) · 2026-12-24

- 修复仅悬停预览、未点击表情时按全局快捷键隐藏面板可能误触发重新呼出、窗口跳动并丢失原聊天窗口关联的问题。
- 改为按面板实际可见状态切换；隐藏时关闭放大预览，取消预览加载及待执行粘贴。
- 保留全部既有表情管理、悬停预览、粘贴及局域网同步功能。作者已实机验证本次问题得到解决。
- 若面板仍可见且已切换聊天窗口，先按一次快捷键隐藏，再按一次呼出以关联新窗口。
- 升级时退出旧版，将 [增量更新包](https://github.com/nemuhorie-afk/Qstamp/releases/download/v3.1.3/Qstamp-3.1.3-Update.zip) 解压至原程序目录，运行 `StartPanel-3.1.3.cmd`；首次使用可下载 [完整便携版](https://github.com/nemuhorie-afk/Qstamp/releases/download/v3.1.3/Qstamp-3.1.3-Portable.zip)。旧版和个人数据保留。

## [v3.1.2](https://github.com/nemuhorie-afk/Qstamp/releases/tag/v3.1.2) · 2026-12-22

### 自 v2.8 累计更新

- 新增快速选图窗口的悬停放大预览，支持 GIF；鼠标移开、点击、翻页或隐藏时立即关闭。
- 修复放大预览后无法粘贴到聊天输入框的问题。复用非激活预览窗口，并保留目标窗口、焦点与剪贴板安全判断。
- 悬停延迟可在 0.1～2.0 秒间按 0.1 秒调整（默认 0.7 秒），支持关闭。
- 移除 v3.1/3.1.1 试用版的按键触发预览。旧按键预览模式自动迁移为悬停，保留既有延迟和关闭偏好；不影响呼出、搜索、跳页快捷键。
- 新增局域网双向同步（v3.0 试作功能）：SHA-256 智能比对查缺补漏、首次并集合并、后续三方比对、冲突预览、双方确认、缺图增量传输及同步前索引备份。无需云服务器，不自动后台同步；仅限可信专用网络，协议未独立审计。
- 个人便携包支持迁移预览设置；保留表情库格式与已有快捷键、分组、标签、窗口偏好。附带预览/同步自检。

### 下载与升级

- 首次使用：[完整便携包](https://github.com/nemuhorie-afk/Qstamp/releases/download/v3.1.2/Qstamp-3.1.2-Portable.zip)，完整解压后双击 `Start.cmd`。
- 已有版本：[增量更新包](https://github.com/nemuhorie-afk/Qstamp/releases/download/v3.1.2/Qstamp-3.1.2-Update.zip)，先关闭管理页并退出旧程序，备份，解压至原目录并双击 `StartPanel-3.1.2.cmd`。个人打包使用 `MakePortable-3.1.2.html`。
- 保留已实机试用的 3.1.2 原包，不修改用户的原表情库或旧版本。详细限制与步骤见[使用说明](使用说明.txt)和[同步说明](局域网同步说明-3.1.2.txt)。

## [v2.8](https://github.com/nemuhorie-afk/Qstamp/releases/tag/v2.8) · 2026-12-19

### 快速选图窗口可自由缩放

- 拖动窗口边框或四角，或双击标题栏最大化、还原。缩略图尺寸不变，空间足够时自动增加行列。默认每页 6 列 × 4 行（24 张），最小 3 列 × 2 行（6 张）。
- 标题栏显示列数、行数和每页容量。缩放时自动重算页码，尽量保留当前浏览位置。窗口变窄时，翻页按钮自动换行。
- 记住手动拖动后的尺寸。最大化或临时避开聊天输入区不会覆盖记录。右键托盘图标可选择「恢复默认窗口大小（6 × 4）」。
- 调整大窗口下的缩略图缓存。同时播放的 GIF 预览最多 24 张，其余动图可悬停预览。原图和粘贴格式保持不变。
- 个人便携包会带上窗口尺寸设置 `Qstamp.window-size.txt`。

### 下载与升级

- **首次使用**　下载 [完整便携包](https://github.com/nemuhorie-afk/Qstamp/releases/download/v2.8/Qstamp-2.8-Portable.zip)，完整解压到可写目录，运行 `Start.cmd`。
- **从 v2.7 升级**　关闭管理页，从托盘退出 Qstamp。将 [升级包](https://github.com/nemuhorie-afk/Qstamp/releases/download/v2.8/Qstamp-2.8-Update.zip) 解压到原来放着 `Start.cmd` 的程序目录，运行 `StartPanel-2.8.cmd`。保留原有表情库和设置，不需要重新导入。若有快捷方式或自启动项，请改为指向新版启动器。
- **回退与迁移**　使用升级包后，退出新版再运行原来的 `Start.cmd` 即可回到 v2.7。制作新版个人包时请打开 `MakePortable-2.8.html`。

## [v2.7](https://github.com/nemuhorie-afk/Qstamp/releases/tag/v2.7)

首次公开发布 Windows 便携版，支持 EIF 导入、分组和标签搜索、快捷键选图、粘贴到聊天草稿及本地迁移。
