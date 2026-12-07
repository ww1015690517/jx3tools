# 桌面工具箱

Windows 工具箱，支持重启罗技 G HUB，以及通过可恢复的缓存占位文件阻止剑网三和剑网三无界的开屏广告。

## 使用方法

- 罗技 G HUB 填写包含 `lghub.exe` 的安装目录。
- 剑网三填写 Windows 临时目录或其下的 `Jx3` 路径。
- 剑网三无界填写 `vk_mb` 或其下的 `temp` 路径。

点击「保存目录」可记住路径。退出游戏后再使用广告拦截或恢复按钮。启用拦截时，已有缓存会移到同级的 `.ToolboxBackup` 目录。点击「恢复默认行为」可恢复原目录。窗口底部显示操作结果。

## 编译

在 Windows PowerShell 中进入仓库目录，使用 .NET Framework 的 C# 编译器执行下面的命令。

```powershell
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:winexe /platform:anycpu /reference:System.Windows.Forms.dll /reference:System.Drawing.dll /out:桌面工具箱.exe NativeToolbox.cs
```

