# GPTSwitch

**Windows 上的 Codex 多账号管理器。** 在 ChatGPT 登录账号和自定义 Responses API 网关之间切换，保留各自的本地会话与配置。项目使用 C#、WPF 和 .NET Framework 4.8，界面为简体中文。

![GPTSwitch 2.2 使用虚构账号展示的管理界面](docs/preview.png)

## 从源码运行

准备 Windows 11 x64、.NET Framework 4.8、Windows PowerShell 5.1 和 Codex CLI。请先在终端确认 `codex --version` 可用。需要桌面切换时，还要安装 Codex 桌面应用并启用 `chatgpt-desktop.exe` 应用执行别名。

1. 下载源码并解压，或克隆仓库。
2. 在项目根目录运行 `build.cmd`。构建脚本使用系统 C# 编译器，打包时需要 `tar.exe`。
3. 打开 `dist\GPTSwitch.exe` 使用免安装版。也可以运行 `dist\GPTSwitch-Setup.exe` 安装到当前用户目录。自行构建的程序没有代码签名。

开发时运行 `dev.cmd` 可以只编译并启动主程序。项目不包含账号、预设网关、API 密钥或模型服务。

## 添加账号

**ChatGPT 登录**　首次启动时检查默认的 Codex 目录。点击「新增账号」，目录留空可创建独立环境。选择「保存并授权」，按 Codex 官方登录流程操作。已有独立环境可填写受信任的本地目录并保存。

**自定义网关**　点击「添加中转站」，输入服务商提供的 HTTPS Base URL 和 API Key。地址应包含服务商要求的路径，例如 `https://example.invalid/v1`，不要追加 `/models` 或 `/responses`。点击「获取模型」或手动输入对话模型 ID。点击「测试连接」会向所填地址发送一条简短请求，可能产生费用。确认后保存。网关需支持 Responses API，部分模型还需要服务商提供 Codex 兼容的模型元数据。图像与专用模型可以复制 ID，不能用作默认对话模型。

**切换与核对**　选择账号行的「切换」，确认后优先激活已有窗口。请在目标窗口核对账号或模型，再新建对话。进程匹配仅代表找到了窗口所属的进程。已经打开的终端、直接从系统启动的 Codex 和其他账号的任务不受切换影响。使用 `GPTSwitch.exe --cli` 可为当前选定环境打开新终端。

| 默认快捷键 | 操作 |
| --- | --- |
| Ctrl + Alt + G | 显示主窗口 |
| Ctrl + Alt + S | 搜索账号并切换 |
| Ctrl + Alt + 1 至 9 | 按列表顺序选择账号 |

快捷键可以在设置中修改或关闭。拖动账号左侧的点阵即可排序。官方账号额度在账号页可见时约每分钟刷新一次，网关额度请向服务商查询。

## 对话接力与隐私

- 「对话接力」允许在另一环境创建本地文字副本。先预览内容，再确认创建。最多保留最近 30 轮完整问答，共 10 万字符。附件和工具记录不复制。接力使用实验性接口，可能受 CLI 版本影响。
- 在目标窗口继续对话时，内容可能发送到目标服务商。请自行检查敏感信息，自动遮盖无法保证完整。同一项目的文件仍然共享。
- 账号元数据和历史记录保存在 `%LOCALAPPDATA%\GPTSwitch\Manager`。新环境在 `%LOCALAPPDATA%\GPTSwitch\p`，各自拥有独立的 `CODEX_HOME`。不要公开这些目录、备份和认证文件。
- 网关密钥通过 Windows 当前用户的 DPAPI 加密，绑定到账号记录和服务地址，启动时经子进程环境传入。请信任本地运行的软件和网关运营方。删除记录或卸载不会清理所有备份和会话，需要撤销密钥时请在服务商处操作。
- 请只使用有权访问的账号和服务。提交问题时不要附带登录文件、真实密钥、账号邮箱或包含私人内容的日志。

## 测试

在已安装 Python 3、Codex CLI 与桌面端运行时的 Windows 环境中，先运行 `build.cmd`，再从项目根目录执行以下命令。

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\tests\test.ps1
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\tests\verify.ps1
```

测试使用临时环境和虚构数据，覆盖配置回滚、凭证隔离、模型解析、对话接力、快捷键、安装包解包及离线布局。它们无法验证服务商实际权限、计费或桌面窗口的在线登录状态。

## 许可证

GPTSwitch 以 [MIT](LICENSE) 许可证发布。内置图标来自 Lucide，保留[第三方许可声明](assets/LICENSE)。本项目为独立开发的社区工具，与 OpenAI 无隶属关系。
