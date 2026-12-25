# 更新记录 · Changelog

## 1.4.0

- 默认跟随本仓库的最新正式版，检查签名和完整性后自动更新。支持从托盘立即检查或关闭自动更新。
- 仅重启计量器。新版启动失败时尝试恢复旧版。内置临时密钥的离线测试覆盖升级和回退，发布密钥保留在 Windows CNG 中。
- 旧版本请先手动升级一次，已有私有同步配对继续有效。

**English**

- Check the latest stable GitHub release, verify its signed manifest and install newer builds. The tray menu offers a manual check and opt-out.
- Restart only the meter and roll back on startup failure. Offline tests use an ephemeral signing key.
- Install this first updater-enabled version manually on older PCs. Existing private sync pairings are preserved.

## 1.3.1

- 主栏的会话和本轮用量自动缩写，悬浮卡片与托盘明细保留完整数字。速率、费用与同步数据保持原有精度。
- 增加单位进位、窄窗口和中英文布局的显示测试。

**English** — The overlay now abbreviates session and turn totals. Hover or open the tray details for exact values. New tests cover rounding at unit boundaries and both interface languages.

## 1.3.0

- 新增可选的拾录同步，按会话更新普通、归档问答和用量。通用版本默认关闭同步。
- 支持按天、模型和档位汇总，保留计时信息、估算费用与未计价标记。新增本机暂停、仅用量和断开选项。
- 每台设备独立授权，使用 Windows 凭据管理器。连接助手和校验文件随版本提供。

**English**

- Optional private sync supports regular and archived chats with per-thread usage summaries. It is off by default.
- Group usage by day, model and tier, including measured time, estimated cost and unpriced usage. Pause, send usage only or disconnect from the tray.
- Each PC pairs independently with Windows Credential Manager. The release includes a setup helper and checksums.

## 1.2.0

- 同一程序支持简体中文和英文。读数可跟随 Codex 界面或手动切换，支持「完全访问」和「Full access」。
- 按请求、模型、上下文长度和处理档位估算 OpenAI API token 费用。计入缓存命中与写入，支持显示会话、本轮和最近一次调用的金额。
- 可选择 21 种显示货币。使用 OpenAI 公开单价和 Frankfurter 参考汇率，默认每天更新，可手动刷新或关闭自动联网。安装包包含离线快照。
- 兼容对象和字符串两种本地会话路径记录，修复部分会话切换后读数消失的问题。

**English**

- One Windows executable now supports English and Simplified Chinese. Follow Codex or select a language in the tray menu.
- Estimate API token costs for the session, current turn and latest call. Each request accounts for its own model, context length, tier, cache reads and writes.
- Choose from 21 currencies. The meter refreshes OpenAI prices and Frankfurter reference rates daily by default. Manual refresh, offline snapshots and an automatic update toggle are included.
- Recognize both string and object chat routes so switching chats no longer hides the overlay when the stored format changes.

## 1.1.0

- 新增随 Codex 打开和关闭的快捷方式入口，并支持可选的 SessionStart 钩子。重复触发保持单实例。
- 关闭最后一个主窗口后自动收起托盘图标和计量器。支持最小化、窗口切换与短时间内的主窗口重建。
- 上下文上限跟随本地会话记录，首条用量事件之前和仅上限变化时也能刷新。
- 增加合成会话、窗口状态与程序退出测试。
- 采用 MITNC-1.0 许可，在程序内嵌入全文，并提供托盘菜单入口。

**English** — Added launch and exit integration, an optional SessionStart hook, context limit updates, lifecycle tests and an embedded MITNC-1.0 license.

## 1.0.0

- 在「完全访问」右侧显示本地会话的累计 token、最近输出速度和会话平均速度。
- 支持悬浮明细、紧凑显示、本轮用量和快速切换会话。
- 在独立的透明窗口绘制读数，适配输入法候选框与多种缩放比例。

**English** — Introduced the click-through overlay with session totals, recent output rate, session average, hover details and compact mode.
