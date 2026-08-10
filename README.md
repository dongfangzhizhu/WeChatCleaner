# WeChatCleaner — .NET 10 WPF 微信重复文件清理工具

## 功能特性

- 🔍 **智能三级扫描**: 文件大小 → 头部哈希 → 全量哈希，100% 准确率
- 🎨 **现代暗色 UI**: WPF 自定义 Fluent 风格主题
- 📋 **可视化文件列表**: 路径/大小/时间/状态，支持列排序
- 🖱️ **右键菜单**: 打开文件位置、标记/取消标记
- 🗑️ **安全清理**: 文件移至系统回收站，可恢复
- ⚡ **异步并发**: async/await 全程不阻塞 UI
- ✅ **MVVM 架构**: CommunityToolkit.Mvvm

## 技术栈

- .NET 10 + WPF
- CommunityToolkit.Mvvm 8.4.0

## 构建运行

```
dotnet run --project WeChatCleaner
```
