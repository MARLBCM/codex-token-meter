# Codex Token Meter

**简体中文** · [English](README.en.md)

一个简单的 Codex token 计算器，帮你统计已用 token 量、平均速率和实时速率。现在也能按 OpenAI 的公开 API 价格估算费用，用你选择的货币显示。

读数跟随 Windows 版 Codex 的当前本地会话，显示在「完全访问」或「Full access」右侧。把鼠标停在数字上就能看明细。

**[下载 Windows x64 程序](https://github.com/MARLBCM/codex-token-meter/releases/latest/download/CodexTokenMeter.exe)** · [版本与校验值](https://github.com/MARLBCM/codex-token-meter/releases/latest) · [反馈问题](https://github.com/MARLBCM/codex-token-meter/issues) · [MITNC-1.0 许可](LICENSE)

Track Codex token usage, output speed and estimated API costs in English or Simplified Chinese. [Read the English guide](README.en.md).

![用模拟数据展示主栏与悬浮明细](docs/preview.png)

*示例使用模拟数据。[查看英文界面](docs/preview.en.png)*

## 快速使用

需要 Windows x64、.NET Framework 4.8、系统自带的 Windows SQLite 和支持本地会话的 Codex 桌面应用。

1. 从 [Releases](https://github.com/MARLBCM/codex-token-meter/releases) 下载独立的 `CodexTokenMeter.exe`，或按下文从源码构建。把程序放在固定目录。
2. 在 Codex 打开本地会话，双击程序。定位到「完全访问」或「Full access」且右侧有空间时显示读数。请保持你需要的权限设置，无需为显示读数提高权限。
3. 将鼠标停在读数上约 150 毫秒，查看输入、缓存命中、输出、推理、上下文上限，以及会话、本轮和最近一次请求的估算费用。单击通知区域的绿色波形图标也可以查看明细。
4. 右键通知区域图标可切换紧凑显示、仅看本轮、暂停和退出。关闭最后一个 Codex 主窗口约 2 秒后计量器自动退出。最小化和切换应用不会终止进程。

首次下载可以在 PowerShell 运行 `Get-FileHash .\CodexTokenMeter.exe -Algorithm SHA256`，将结果与同一版本的 `SHA256SUMS.txt` 核对。更新清单带有独立的发布签名。EXE 和可选配对助手没有 Windows Authenticode 证书签名。

## 自动更新

**从 v1.4.0 开始默认开启。** 旧版需要先升级一次。右键托盘图标退出旧计量器，用新版覆盖原位置的 `CodexTokenMeter.exe` 后重新启动。保留原有快捷方式、连接和偏好，已配对设备无需重新配对。

- 计量器在启动后检查是否到期，运行期间约每小时读取一次 [最新正式版](https://github.com/MARLBCM/codex-token-meter/releases/latest) 的 [update.json](https://github.com/MARLBCM/codex-token-meter/releases/latest/download/update.json)。跳过草稿、预发布、同版和低版本。不需要 GitHub 登录或 API 密钥。
- 下载地址固定为本仓库对应标签的程序。用内置公钥验证 RSA-PSS / SHA-256 清单签名，再核对文件长度、SHA-256、产品与版本。自动更新仅替换 EXE，不运行下载的脚本。缺失签名、格式错误或内容不一致时保留旧版。
- 安装时只重启计量器，保留 Codex 会话。更新助手会先备份旧文件，新版无法正常启动时尝试恢复并重新启动旧版。没有额外开机项或常驻更新服务。
- 右键托盘图标，打开「版本更新」，可查看当前版本和检查状态、立即检查并更新、关闭自动安装。网络失败后约 15 分钟重试，自动回退后等待 24 小时再自动尝试。手动检查不受这个间隔限制。
- 自动替换需要以普通用户身份运行，文件名保持 `CodexTokenMeter.exe`，放在当前用户可写的本地固定磁盘目录。改名、提权或只读安装时请手动替换。

<a id="recall"></a>

## 拾录私有同步（可选）

**通用版默认关闭会话与用量同步。** 仅在本机查看读数，下载 EXE 即可。此仓库和 Release 不含个人站点地址、配对密钥、用户记录或托管后端。跨电脑功能需要你拥有兼容的私有「拾录」站点，并在每台 Windows 电脑上分别授权。

1. 在自己的私有站点打开「设备同步」。从该页复制连接指令，在需要连接的电脑上发送给已登录同一账号的 Codex。
2. 首次连接需要同一版本的 [计量器](https://github.com/MARLBCM/codex-token-meter/releases/latest/download/CodexTokenMeter.exe)、[连接助手](https://github.com/MARLBCM/codex-token-meter/releases/latest/download/Connect-Recall.ps1) 和 [校验值](https://github.com/MARLBCM/codex-token-meter/releases/latest/download/SHA256SUMS.txt)。核对两个文件的 SHA-256 后再运行。助手只用于配对。
3. 核对托盘「拾录同步」和站点中显示的 10 位设备校验码，在站点批准你认识的设备。无需复制或输入 API 密钥。不要把任何访问令牌粘贴进聊天。
4. 此后用 `--launch-codex` 快捷方式或已信任的会话入口打开 Codex。计量器运行时约每 15 秒检查记录，断网后退避重试，退出后停止工作。下次启动会重新核对本地记录。

托盘菜单支持「立即同步」「暂停本机同步」「同步可见问答」和「断开这台电脑」。取消问答后只同步用量。暂停显示和暂停同步是独立设置。在站点中撤销授权可阻止对应设备继续写入。断开设备时还会删除本机的专用连接凭据。已上传的历史副本需在站点中单独移除。

### 同步范围与限制

- 仅处理获准的本地桌面主会话，包括普通和归档。按账号及工作区限制新增会话。无归属的旧记录仅按配对时确认的清单处理。无法确认归属的新记录需要重新核对清单或在私有站点手动导入。
- 问答模式发送提问、正式回答及时间。跳过工具结果、附件、系统与开发者消息、推理过程和中间进度。常见密钥会被遮盖，无法保证识别所有敏感信息。处理机密内容前建议切换到仅用量或暂停同步。
- 用量按 UTC+8 日期、模型和处理档位汇总，包含 token 分类、请求次数、计时、估算美元费用以及人民币参考汇率。未知模型计入用量，无法报价的部分不计入费用。这些统计与官方个人资料及订阅账单独立。
- 站点按原会话的稳定指纹去重。两台电脑上同一份会话只计一次。相同、较旧或有冲突的文本不会覆盖站点中更新的问答。移除站点副本会阻止自动重传，直到手动重新导入。单条会话筛选后的文本上限为 1.4 MB，超出时仍可同步用量。
- 同步是单向的，供跨设备查阅和统计。不会改写另一台电脑的 Codex 数据库或恢复运行中的任务。

### 给本机配对工具的说明

只在用户明确授权后操作。用 Sites 的 `get_site` 核实正式地址、所有者与私有受众，访问列表只能包含该所有者。用 `list_threads` 的 `history` 模式按页读取本机普通及归档 Codex 主会话，排除远程主机与附属任务。连接时在交互式隐藏输入终端启动 `Connect-Recall.ps1 -MeterPath <EXE绝对路径>`，等提示就绪后从标准输入写入一行 UTF-8 JSON。

字段为 `url`（核实过的 HTTPS 站点根地址）、`authorization`（该站点的服务凭据）、`name`（设备名）、`mode`（`visible-and-usage` 或 `usage-only`）、`anchor`（本机当前会话 ID）和 `threadIds`（已确认 ID 数组）。不要把 JSON 或凭据写入参数、环境变量、日志、源码、剪贴板、文件或聊天。缺少私有服务访问或安全输入通道时停止配对，保留本地功能。不要读取 Codex 登录文件。

## 语言、货币与费用

右键托盘里的绿色波形图标即可切换。语言、货币和费用偏好会保留到下次启动。

| 菜单 | 用途 |
| --- | --- |
| 语言 / Language | 跟随 Codex、简体中文或 English。自动模式先使用 Windows 界面语言，识别到权限标签后跟随标签。 |
| 显示货币 | 默认参考界面语言和 Windows 地区。简体中文通常显示人民币，香港、澳门、台湾和新加坡使用对应地区的货币。英文在美国显示美元，在英国显示英镑。手选货币后，切换语言不会更改货币。 |
| API 费用与价格 → 费用明细 | 查看普通输入、缓存命中、缓存写入和输出的金额，以及有报价的请求数。 |
| API 费用与价格 → 缺失档位时使用 | 优先采用请求记录的档位。未记录时按当前 Codex 配置推定，也可以指定 Standard、Fast 或 Ultrafast。 |
| API 费用与价格 → 立即更新价格和汇率 | 手动刷新公开报价。这里也能关闭自动更新或隐藏费用。 |

支持 21 种货币，包括 CNY、USD、EUR、GBP、HKD、TWD、JPY、SGD、CAD、AUD、KRW、INR、CHF、NZD、BRL、MXN、THB、MYR、PHP、IDR 和 MOP。

### 费用怎么算

**≈ 表示按公开 API token 单价估算的等值费用。** 实际订阅用量、优惠和扣费以服务商账单为准。估算只覆盖日志里的模型 token，未计工具调用费、税费、区域加价或专属折扣。

- 逐次使用请求的模型和档位。普通输入等于总输入减去缓存命中和写入。分别计算普通输入、缓存读取、写入、输出，再把每次请求的美元金额相加。推理 token 已包含在输出里。[OpenAI 官方价格](https://developers.openai.com/api/docs/pricing/)
- 有长上下文价格的模型，按单次请求的总输入量（含缓存）选择价格。当前分界为 272,000，超过后整次请求按长上下文价计。上下文窗口大小和会话累计量都不会触发长上下文价。
- 缓存写入按记录中的 30 分钟或 12 小时计价。写入时长缺失时按 30 分钟估算。[缓存计价规则](https://developers.openai.com/api/docs/guides/prompt-caching)
- 未记录档位时读取 `config.toml` 顶层的 `service_tier`，`priority` 对应 Fast，缺省为 Standard。推定档位会明确标记。更新报价或改变缺失档位设置后，会用新假设重算历史记录。[Fast 模式说明](https://developers.openai.com/api/docs/guides/fast-mode)
- 用 [Frankfurter](https://frankfurter.dev/) 的美元参考汇率换算，明细中可见汇率和日期。更新汇率只影响换算结果。`—` 表示没有可用报价，`*` 表示只有部分用量可计价。小额保留更多小数。

### 随 Codex 打开

最简单的方式是为这个程序建立 Windows 快捷方式，在「目标」中给可执行文件的路径追加一个空格和 `--launch-codex`。例如把下列路径换成实际安装位置。

```text
"C:\Apps\CodexTokenMeter\CodexTokenMeter.exe" --launch-codex
```

以后从此快捷方式打开 Codex。它使用 Windows 注册的应用标识激活桌面应用，等待主窗口出现并加载计量器。不会添加 Windows 登录启动项。重复打开仍然只保留一个计量器实例。

如果希望保留原来的入口，也可以按 [Codex Hooks 文档](https://learn.chatgpt.com/docs/hooks) 为本地会话添加可选的 SessionStart 命令。把下面的示例合并进已有的 `hooks.json`，保留其他钩子，并将路径改成实际路径。

```json
{
  "hooks": {
    "SessionStart": [
      {
        "matcher": "^(startup|resume|fork|clear)$",
        "hooks": [
          {
            "type": "command",
            "command": "\"C:\\Apps\\CodexTokenMeter\\CodexTokenMeter.exe\" --codex-session",
            "async": true,
            "timeout": 5
          }
        ]
      }
    ]
  }
}
```

在 Codex 设置里核对路径，确认受信任后再启用。这个入口在启动、恢复、分叉或清空本地会话时触发。只打开首页时，尚未产生会话事件。卸载时先移除对应的命令和快捷方式，退出计量器后删除程序。

## 数字怎么读

主栏将会话累计和本轮用量缩写为 `K`（千）、`M`（百万）和 `B`（十亿）等单位，最多保留一位小数。窗口很窄时会进一步取整。例如主栏显示 `1.3M tokens` 时，悬停或单击托盘图标可以看到精确的 `1,284,600`。计费和同步始终使用完整数字。

| 显示 | 计算方式 |
| --- | --- |
| 会话累计 | 使用日志的会话累计量，必要时从本地索引读取。缓存命中包含在输入中，推理包含在输出中。累计量可能超过单次上下文上限。 |
| 本轮累计 Δ | 仅计算当前轮次的用量。切换此选项后，均速仍覆盖整段会话。 |
| 当前输出速度 | 用最近的输出增量除以相应生成时间。最多保留最近 20 秒内的 4 个样本，单位为 t/s。空闲显示 0，缺少测速样本显示「—」。 |
| 会话平均速度 | 用所有可计时轮次的输出 token 总量除以对应总秒数。排除轮次之间的等待和可识别的工具等待，可能包括网络与首字延时。 |
| 最近调用 / 上下文上限 | 最近一次请求上报的总 token 和会话事件给出的有效窗口。即使用量未增加，窗口也可以随新一轮更新。 |

Codex 分批写入用量事件，长回复中读数可能间歇更新。程序不预测尚未上报的 token。

## 工作方式与隐私

- 只读访问 `CODEX_HOME` 或用户目录下的 `.codex`。从 `.codex-global-state.sqlite` 取得当前本地会话标识，从 `state_*.sqlite` 与 `thread_history_*.sqlite` 读取索引及轮次状态。按行扫描对应的会话日志，提取用量、模型、档位和轮次信息。
- 切换会话后先显示该会话的累计量，再在后台补齐明细。最近 6 个会话在内存中保留读取位置。切换到没有本地记录的页面时收起读数。
- 窗口位于前台时，在内存中匹配底部区域的橙色标签和加号特征。使用透明、鼠标可穿透的独立窗口，不占用输入框布局，不抢键盘焦点。狭窄时缩短数字或省略部分字段。空间不足时可从托盘查看。
- 未配对时不会上传会话或用量。已配对时只向指定的私有站点发送授权范围内的数据。连接凭据由当前用户的 Windows 凭据管理器保管，另在本机保存已授权旧会话的指纹清单。计量器不保存截屏和原始日志副本，不读剪贴板，不记录按键。可选的 `--diagnostics` 仅在运行期间通过内存映射提供状态、数字、会话标识前缀等诊断信息，默认关闭。
- 默认首次启动和之后每 24 小时在后台下载 [OpenAI 价格表](https://developers.openai.com/api/docs/pricing.md) 与 [Frankfurter 汇率](https://frankfurter.dev/)。所有用户使用相同的两个 HTTPS 请求。失败时保留最近一次有效数据或内置快照，运行期间一小时后重试。关闭计量器后停止更新。
- 偏好和报价缓存位于 `%LOCALAPPDATA%\CodexTokenMeter`。软件更新、价格更新和私有同步独立控制。要离线启动，请保持私有同步未连接或暂停，在该目录的 `billing.txt` 中设置 `sync=off`，并在 `updates.txt` 中设置 `auto=off`。版本检查只向 GitHub 和其发布文件服务发出下载请求，不携带聊天内容、配对凭据或用量。

在 OpenAI.Codex 26.1218.6710.0 简体中文界面验证过本机数据，英文定位使用多字体、明暗主题和缩放测试。普通云端聊天、远程任务、其他权限标签或其他界面语言可能无法显示。客户端更新后，本地数据格式和定位逻辑也可能需要调整。

## 从源码构建

在 x64 Windows 上解压源码，用 PowerShell 在源码根目录运行以下命令。构建使用系统 .NET Framework 编译器，无需还原 NuGet 依赖。

```powershell
.\build.ps1 -Test
```

产物是 `bin\CodexTokenMeter.exe`，示例图是 `bin\HoverExample.png` 和 `bin\HoverExample.en.png`。去掉 `-Test` 可只构建程序。随包的 `data` 目录包含已注明日期的公开报价快照，测试无需联网。

测试使用合成会话、独立数据库和测试窗口，覆盖数据去重、跨轮均速、上下文变化、连续切换、布局缩放以及退出行为。可选的 `-ImeFixture` 参数接受本地测试图片，用于复测输入法候选框遮挡。请勿把包含个人信息的截图或日志提交到仓库。

### 发布者签名流程

普通用户无需签名。发布维护者在原签名电脑的原 Windows 用户下更新 `src/Program.cs` 的版本常量和 `src/app.manifest` 的版本号。完成测试后执行以下步骤，示例中的版本应与 EXE 的实际版本相同。

```powershell
.\build.ps1 -Test
.\Sign-Release.ps1 -Version 1.4.0
```

将 `bin\release` 的五个文件一起上传到与版本号对应的 GitHub 正式版（标签如 `v1.4.0`），将其设为 Latest。不得在签名后重新构建并替换其中的 EXE。`update.json` 是自动更新所需的签名清单。

客户端使用 `data/update-key.txt` 中的公钥。私钥保存在发布者的 Windows CNG 当前用户密钥库，禁止导出。脚本不会自动更换已有公钥。如果密钥丢失，须通过可信渠道手动安装内置新公钥的版本。测试只用临时密钥，不需要发布私钥。

## 命令行参数

| 参数 | 行为 |
| --- | --- |
| 无参数 | 连接已打开的 Codex。如果已有计量器，则打开明细。 |
| `--launch-codex` | 激活桌面应用并等待主窗口。 |
| `--follow-codex` | 只等待桌面宿主出现，最多 45 秒。 |
| `--codex-session` | 从 SessionStart 触发，检测到桌面宿主才加载计量器。 |
| `--exit` | 通知本次 Windows 登录会话中的计量器退出，保留 Codex。 |
| `--no-updates` | 仅本次启动禁用软件更新，不改变价格或私有同步设置。 |

## 许可

Copyright (c) 2026 MARLBCM

本项目采用 [MIT + NO CLAUDE License (MITNC-1.0)](LICENSE)，标识符为 `LicenseRef-MITNC-1.0`。这是一份带有特定排除条款的源码可用许可。第 2 条明确排除 Anthropic, PBC、其关联方及条款定义的其他主体。独立第三方为自身目的选择工具的情形也由该条说明。

分发时请保留版权声明、授权声明和排除条款。完整许可随程序嵌入，可在通知区域右键选择「查看许可证」。具体范围以 [LICENSE](LICENSE) 为准。[上游许可模板](https://github.com/the-shop/mitnc)
