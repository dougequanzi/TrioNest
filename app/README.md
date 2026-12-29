# TrioNest 开发说明

先在[项目根目录](../README.md)运行构建脚本。Windows 自带的 .NET Framework C# 编译器直接编译各模块，并读取 `assets_v2/skin_manifest.json` 指定的图像。

| 路径 | 内容 |
| --- | --- |
| [Program.cs](Program.cs) | 入口、桌面窗口、时钟、拖拽和动作调度 |
| [core](core) | 需求、作息、习惯、室内座位与互动、传星星、工作关照、单窗口采集和陪看反应 |
| [ui](ui) | 主窗口、客厅分层绘制与双向拖放、角色窗口、气泡、图鉴、手账、彩排、陪看授权与观察面板 |
| [activity](activity) | 三路本机工作记录的读取和多会话判断 |
| [quota](quota) | 额度、余额、账本和缓存 |
| [checks](checks) | 隔离自测与示例截图，输出保存在未跟踪的 `checks/artifacts/` |

[同居屋操作与验收](../docs/v3.0-同居屋.md) · [陪看反应和观察面板](../docs/v2.8.3-陪看的生命感.md) · [单窗口采集](../docs/v2.8-授权陪看.md) · [情绪彩排](../docs/v2.7-情绪彩排.md) · [绑定与诊断](../docs/v2.6-开源与定制.md) · [外置台词和立绘](../docs/自定义素材.md)

## 验证改动

在交互式桌面运行 `.\app\build.ps1 -ParlorBench`，可额外检查客厅动画、60 秒静置与 100 次开合回收。

```powershell
.\app\build.ps1 -Test
.\app\build.ps1 -Test -Package
```

自测会短暂创建测试窗口，请在已解锁的 Windows 图形桌面运行。自测使用临时档案和模拟工作数据，不需要真实账号。带 `-Package` 时，测试和校验均通过才会在 `发布/` 下生成 ZIP，已有同名文件会保留。

可用 `.\app\build.ps1 -WatchTest` 验证 Windows 单窗口采集。测试只采集它自己创建的测试窗口，包含约 32 秒的静止画面。持续集成使用 `.\app\build.ps1 -Runner -Package`，跳过真实采集和物理桌面命中检查。

修改适配器时请补充合成样本，不要提交真实会话、账号、快照或存档。需要手动核验本机来源时，参见[数据源适配说明](../docs/数据源适配变更备忘.md)。长期运行指标请参见[常驻资源验收](../docs/常驻资源验收.md)。
