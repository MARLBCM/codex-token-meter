# Codex Token Meter

一个简单的 Codex token 计算器，帮你统计已用 token 量、平均速率和实时速率。

在 Windows 版 Codex 的「完全访问」右侧就能看到这三个数字。鼠标停在读数上可展开用量明细，移开后继续输入。

**[下载 Windows x64 程序](https://github.com/MARLBCM/codex-token-meter/releases/latest/download/CodexTokenMeter.exe)** · [版本与校验值](https://github.com/MARLBCM/codex-token-meter/releases/latest) · [反馈问题](https://github.com/MARLBCM/codex-token-meter/issues) · [MITNC-1.0 许可](LICENSE)

A local, unofficial token and output rate overlay for Codex on Windows. The current release recognizes the Simplified Chinese “完全访问” label.

![用模拟数据展示主栏与悬浮明细](docs/preview.png)

*图中是模拟数据。不同会话的用量与上下文上限由本机 Codex 上报。*

## 快速使用

需要 Windows x64、.NET Framework 4.8、系统自带的 Windows SQLite 和支持本地会话的 Codex 桌面应用。

1. 从 [Releases](https://github.com/MARLBCM/codex-token-meter/releases) 下载独立的 `CodexTokenMeter.exe`，或按下文从源码构建。把程序放在固定目录。
2. 在 Codex 打开本地会话，双击程序。只有在成功定位到「完全访问」及其右侧可用空间时才会绘制读数。请保持你需要的权限设置，无需为显示读数提高权限。
3. 将鼠标停在读数上约 150 毫秒，查看输入、缓存命中、输出、推理、本轮累计和上下文上限。单击通知区域的绿色波形图标也可以查看明细。
4. 右键通知区域图标可切换紧凑显示、仅看本轮、暂停和退出。关闭最后一个 Codex 主窗口约 2 秒后计量器自动退出。最小化和切换应用不会终止进程。

发布的程序未做代码签名。可以在下载目录运行 `Get-FileHash .\CodexTokenMeter.exe -Algorithm SHA256`，将结果与同一版本的 `SHA256SUMS.txt` 核对。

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

| 显示 | 计算方式 |
| --- | --- |
| 会话累计 | 使用日志的会话累计量，必要时从本地索引读取。缓存命中包含在输入中，推理包含在输出中。累计量可能超过单次上下文上限。 |
| 本轮累计 Δ | 仅计算当前轮次的用量。切换此选项后，均速仍覆盖整段会话。 |
| 当前输出速度 | 用最近的输出增量除以相应生成时间。最多保留最近 20 秒内的 4 个样本，单位为 t/s。空闲显示 0，缺少测速样本显示「—」。 |
| 会话平均速度 | 用所有可计时轮次的输出 token 总量除以对应总秒数。排除轮次之间的等待和可识别的工具等待，可能包括网络与首字延时。 |
| 最近调用 / 上下文上限 | 最近一次请求上报的总 token 和会话事件给出的有效窗口。即使用量未增加，窗口也可以随新一轮更新。 |

Codex 分批写入用量事件，长回复中读数可能间歇更新。工具不会预测尚未上报的 token，也不会估算账单或套餐余额。

## 工作方式与隐私

- 只读访问 `CODEX_HOME` 或用户目录下的 `.codex`。从 `.codex-global-state.sqlite` 取得当前本地会话标识，从 `state_*.sqlite` 与 `thread_history_*.sqlite` 读取索引及轮次状态。按行扫描对应的本地会话日志，只解析用量与轮次事件。
- 切换会话后先显示该会话的累计量，再在后台补齐明细。最近 6 个会话在内存中保留读取位置。切换到没有本地记录的页面时收起读数。
- 窗口位于前台时，在内存中匹配底部区域的橙色标签和加号特征。使用透明、鼠标可穿透的独立窗口，不占用输入框布局，不抢键盘焦点。狭窄时缩短数字或省略部分字段。空间不足时可从托盘查看。
- 计量器不需要 API 密钥，无联网采集，不保存截屏和会话副本，不读剪贴板，不记录按键。可选的 `--diagnostics` 仅在运行期间通过内存映射提供状态、数字、会话标识前缀等诊断信息，默认关闭。

当前验证环境为 OpenAI.Codex 26.1218.6710.0 的简体中文界面。普通云端聊天、远程任务、不同权限标签或其他界面语言可能无法显示。客户端更新后，本地数据格式和定位逻辑也可能需要调整。

## 从源码构建

在 x64 Windows 上解压源码，用 PowerShell 在源码根目录运行以下命令。构建使用系统 .NET Framework 编译器，无需还原 NuGet 依赖。

```powershell
.\build.ps1 -Test
```

产物是 `bin\CodexTokenMeter.exe`，示例图是 `bin\HoverExample.png`。去掉 `-Test` 可只构建程序。

测试使用合成会话、独立数据库和测试窗口，覆盖数据去重、跨轮均速、上下文变化、连续切换、布局缩放以及退出行为。可选的 `-ImeFixture` 参数接受本地测试图片，用于复测输入法候选框遮挡。请勿把包含个人信息的截图或日志提交到仓库。

## 命令行参数

| 参数 | 行为 |
| --- | --- |
| 无参数 | 连接已打开的 Codex。如果已有计量器，则打开明细。 |
| `--launch-codex` | 激活桌面应用并等待主窗口。 |
| `--follow-codex` | 只等待桌面宿主出现，最多 45 秒。 |
| `--codex-session` | 从 SessionStart 触发，检测到桌面宿主才加载计量器。 |
| `--exit` | 通知本次 Windows 登录会话中的计量器退出，保留 Codex。 |

## 许可

Copyright (c) 2026 MARLBCM

本项目采用 [MIT + NO CLAUDE License (MITNC-1.0)](LICENSE)，标识符为 `LicenseRef-MITNC-1.0`。这是一份带有特定排除条款的源码可用许可。第 2 条明确排除 Anthropic, PBC、其关联方及条款定义的其他主体。独立第三方为自身目的选择工具的情形也由该条说明。

分发时请保留版权声明、授权声明和排除条款。完整许可随程序嵌入，可在通知区域右键选择「查看许可证」。具体范围以 [LICENSE](LICENSE) 为准。[上游许可模板](https://github.com/the-shop/mitnc)
