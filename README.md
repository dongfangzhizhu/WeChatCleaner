# WeChatCleaner — .NET 10 WPF 微信重复文件清理工具

## 功能特性

- 🔍 **智能三级扫描**: 文件大小 → 头部哈希 → 全量哈希，100% 准确率
- 🎨 **现代暗色 UI**: WPF 自定义 Fluent 风格主题
- 📋 **可视化文件列表**: 路径/大小/时间/状态，支持列排序
- 🖱️ **右键菜单**: 打开文件位置、标记/取消标记
- 🗑️ **安全清理**: 文件移至系统回收站，可恢复
- ⚡ **异步并发**: async/await 全程不阻塞 UI
- ✅ **MVVM 架构**: CommunityToolkit.Mvvm
- 🔄 **Windows 自动更新**: 启动时检查 GitHub Releases，下载后校验 SHA-256 并自动重启升级

## 技术栈

- .NET 10 + WPF
- CommunityToolkit.Mvvm 8.4.0

## 构建运行

```
dotnet run --project WeChatCleaner
```

## Windows 发布

项目只发布 Windows x64 版本。修改 `WeChatCleaner/WeChatCleaner.csproj` 中的
`Version` 后提交对应的 `v<版本号>` 标签，GitHub Actions 会自动执行 self-contained
发布、生成 `WeChatCleaner-win-x64.zip` 和 `update.json`，并创建 GitHub Release：

```powershell
git tag v1.0.0
git push origin v1.0.0
```

客户端从固定的 GitHub Releases 地址获取 `update.json`。只有 HTTPS 下载地址、合法
版本号、64 位 SHA-256 且下载包校验成功时才会升级；网络不可用时不会影响正常使用。

> 注意：首次启用自动更新前，需要先通过上面的工作流创建至少一个 Release。生产环境
> 建议进一步为发布包增加 Authenticode 签名，并保护仓库的 Release 写入权限。

## 已知问题与安全说明

- 扫描目录越大，当前实现会进行两次目录枚举，可能产生额外 IO；扫描会忽略无权限文件。
- 清理操作仅移入回收站，并拒绝目录和重解析点，仍建议用户只选择明确的微信缓存目录。
- 当前不支持差分更新、自动回滚 UI 和更新签名；SHA-256 可防传输损坏，但不能替代代码签名。
