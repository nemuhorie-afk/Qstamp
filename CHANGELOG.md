# Qstamp 更新记录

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
