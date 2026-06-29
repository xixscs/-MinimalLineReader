# MinimalLineReader — 极简单行阅读器

一个极简的 Windows 桌面逐行阅读器，帮助你逐行聚焦阅读 TXT 和 EPUB 文件。

## 特性

- **极简窗口**：466×32 像素，每次只显示一行文字，零干扰
- **隐私防窥**：鼠标移出文字区域，内容自动隐藏
- **多格式支持**：TXT（自动检测编码）和 EPUB 电子书
- **键盘导航**：W/↑ 上一行，S/↓ 下一行，小键盘 8/2 也支持
- **鼠标滚轮**：滚轮上下翻行
- **查找跳转**：Ctrl+F 搜索关键字，支持多结果选择
- **目录跳转**：自动识别章节标题，右键菜单一键跳转
- **阅读进度**：自动保存每个文件的阅读位置
- **文本换行**：长文本自动分段，智能适配窗口宽度

## 快捷键

| 按键 | 功能 |
|------|------|
| `W` / `↑` / `Numpad 8` | 上一行 |
| `S` / `↓` / `Numpad 2` | 下一行 |
| 鼠标滚轮上/下 | 翻行 |
| `Ctrl+O` | 打开文件 |
| `Ctrl+F` | 查找并跳转 |
| `Esc` | 退出 |

## 右键菜单

- 打开文件 — 选择 TXT 或 EPUB 文件
- 查找并跳转 — 关键字搜索
- 目录跳转 — 自动识别章节并跳转
- 回到第一行 — 重置阅读位置
- 退出

## 构建

需要 .NET Framework 4.0+：

```powershell
powershell -ExecutionPolicy Bypass -File lib/build.ps1
```

或直接使用 csc.exe：

```cmd
C:\Windows\Microsoft.NET\Framework\v4.0.30319\csc.exe ^
  /target:winexe /out:Reader.exe ^
  /win32manifest:lib/app.manifest ^
  /win32icon:lib/app.ico ^
  /reference:System.dll;System.Core.dll;System.Drawing.dll;System.Windows.Forms.dll;System.Xml.dll;System.Xml.Linq.dll;System.IO.Compression.dll;System.IO.Compression.FileSystem.dll ^
  lib/Program.cs
```

## 项目结构

```
├── Reader.exe          # 编译后的可执行文件
└── lib/
    ├── Program.cs      # 主程序源码（C# WinForms）
    ├── build.ps1       # 编译脚本
    ├── index.html      # Web 版阅读器
    ├── app.ico         # 应用图标
    └── app.manifest    # 程序清单
```
