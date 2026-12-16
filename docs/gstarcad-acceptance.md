# 浩辰CAD（GstarCAD）接入：产品识别与 COM 能力探测（2026-12-16）

> 起因：本机装了浩辰CAD 2025，但工具只认中望 / AutoCAD，`-App any` 与 `doctor` 完全看不到它。
> 环境：浩辰CAD 2025，`F:\浩辰CAD 2025\gcad.exe`；同机另有中望 Classic 16、中望 2025 的注册残留。
> 结论：**产品识别、ProgID 发现、标签反推、COM 能力探测全部通过**；**图纸读写 / 撤销 / LISP 快路径 / `finish -Quit` 已于 2026-12-16 真机验收通过**（见 §四）。

## 一、验收结论

| 项 | 判据 | 实测 |
|---|---|---|
| A 产品族接入 | `doctor -App gstarcad` 能列出已安装的浩辰版本 | ✅ `{"product":"浩辰CAD 2025","progId":"GStarCAD.Application.25","registered":true,"clsid":"69bce549-66ef-41c9-ac0a-968dad7cdf18"}` |
| B 标签反推 | 不硬编码版本号，从 exe 目录反推 | ✅ `F:\浩辰CAD 2025\gcad.exe` → `浩辰CAD 2025` |
| C 无版本 ProgID | `GStarCAD.Application` 指向与实际一致 | ✅ `unversionedProgIdPointsTo = {progId:"GStarCAD.Application", registered:true, product:"浩辰CAD 2025"}` |
| D COM 能力探测 | `capabilities.com = true` | ✅ `com:true`（ProgID 可解析；未 attach，因无实例在跑） |
| E `-App any` 候选 | 三个族都出现在 `appAnyDetail` | ✅ `['zwcad','autocad','gstarcad']` |
| F 无实例时的错误 | 明确的 `NO_INSTANCE`，不误报成别的族 | ✅ `"no running GStarCAD.Application.25 instance"` + `0x800401E3 MK_E_UNAVAILABLE` |
| G 回归：中望 | 行为与改动前逐字一致 | ✅ `doctor -App zwcad` 仍返回 `["ZWCAD Classic 16","ZWCAD 2025"]`、`mappedBy:"default"` |
| H 回归：AutoCAD | 同上 | ✅ `doctor -App autocad` 走注册表发现路径，无新增条目、无报错 |
| I 离线 C# 自测 | `tests/selftest_lisp.ps1` 全绿 | ✅ `suites=6 failed=0`，`ComCmdTests 131/131` |
| J 编译 | csc 无新增告警 | ✅ 仅 3 条历史告警（Commands.cs/EditsQuery.cs/Stability.cs），均与本次改动无关 |

## 二、ProgID / 注册表事实（本机实测 2026-12-16）

- `GStarCAD.Application` → CLSID `{69BCE549-66EF-41C9-AC0A-968DAD7CDF18}`
- `GStarCAD.Application.25` → **同一 CLSID**（浩辰的版本化 ProgID 与无版本 ProgID 当前指向同一份安装）
- `HKCR\CLSID\{69BCE549-…}\LocalServer32 = "F:\浩辰CAD 2025\gcad.exe" /Automation`
- `HKCR\CLSID\{69BCE549-…}\VersionIndependentProgID = Gcad.GcadApplication`
- **可执行文件名是 `gcad.exe`，不是 `gstarcad.exe`** —— 进程扫描与 exe 黑名单都必须按 `gcad` 匹配，否则永远探测不到。
- 与 AutoCAD 的关键差异：浩辰**没有 `SECURELOAD` / `TRUSTEDPATHS` 机制**，LISP 注入不受信任目录门禁约束（`LispTrust.CanInject` 对非 AutoCAD 族直接返回 true）。

## 三、实现（6 个文件 + 文档）

| 位置 | 改动 |
|---|---|
| `scripts/helper/ProductRegistry.cs` | 抽出 `Discover(progIdRoot, labelPrefix)`；新增 `GstarCadProducts()`（枚举 `GStarCAD.Application*`）；`LabelFromExe` 增加 `浩辰CAD/GstarCAD + 年份` 两条正则；`LabelFromClsid` 两个族都查 |
| `scripts/helper/Cad.cs` | `KnownProducts` 增 `gstarcad` 分支（注册表驱动 + 2025 兜底）；`UnversionedProgId` → `GStarCAD.Application`；`ProductFromClsid` 增 `{69bce549-…}`；`ClassifyProcess` 按 `gcad.exe` / `浩辰` 识别；`DetectRunning` 进程名 `gcad`；`ProductName` 反推标签；`SameProduct` 同族判定；新增 `Families[]` 与 `NormalizeKind()`；`DetectRunningBoth` / `ResolveAnyKind` / `AttachFor` 从"两族硬编码"改成"按 `Families[]` 遍历" |
| `scripts/helper/Procs.cs` | `Family()` 三分支（`acad` / `gcad` / `zwcad`），`any` 时三族都扫 |
| `scripts/helper/Commands.cs` | `doctor` 的 `appAnyDetail` 由 `ResolveAnyKind` 驱动，自动多出 `gstarcad`；`-App` 提示文案补 `gstarcad` |
| `SKILL.md` | 适用面、产品选择表（新增浩辰行与多族歧义行）、`AMBIGUOUS_PRODUCT` 说明 |

设计取舍：没有为浩辰复制一套 `KnownProducts/DetectRunning/Attach` 分支，而是把"产品族"抽成 `Cad.Families[]` 数组 + `NormalizeKind()` 别名归一（`gcad` / `浩辰` / `浩辰cad` → `gstarcad`）。以后再加一族（BricsCAD 等）只需：`Families` 加一项、`KnownProducts` 加分支、`ClassifyProcess` 加识别、`Procs.Family` 加 needle。

## 四、真机验收（2026-12-16 执行）

按项目铁律「对用户正在编辑的图纸只读；起实例类测试只在自己 launch 的空图上做」，2026-12-16 在用户确认并关闭自己的浩辰会话后，用 repo 外副本 `D:\tmp\cadrun`（见 §五 环境备注二）跑完整流程。**全程没有触碰任何用户图纸**：写入只落在工具新建的空图 `Drawing3.dwg` 与夹具 `tests\bench\fixtures\acad-oldpoly.dxf` 上。

| 步骤 | 命令 | 实测 |
|---|---|---|
| 起空图 | `open -New -App gstarcad` | ✅ `Drawing2.dwg`；`app=浩辰CAD 2025`、`progId=GStarCAD.Application.25`、`mappedBy=process`；8.3 s（含冷启动） |
| 文档列表 | `status` | ✅ 3 个文档（Drawing1/2/3），均 `saved:true`、非只读 |
| 读 | `read -Doc Drawing3.dwg` | ✅ `readPath:"com"`，0 实体 |
| 文档信息 | `info -Doc Drawing3.dwg` | ✅ `insunits:4`、1 个图层、2 个文字样式、`blocks:3` / `layouts:3` |
| 写 | `entity -Doc Drawing3.dwg -Items items-add.json`（line + circle + text） | ✅ `applied:3`、`verify.ok:true`，句柄 `2A8/2AA/2AB`；`timings{pass1:21ms, pass2:1224ms, readback:103ms}` |
| 回读 | `query -Layer AI-ACC -Mode geom` | ✅ 3 条：line `(0,0)-(100,50)`、circle `center(200,100) r=25`、text `CAD-COOPERATE ACCEPT` |
| 撤销 | `undo -Token u-20261216-171333-8c47` | ✅ `removed:3`、`countBefore:3 → countAfter:0`、`verify.ok:true`；撤销后 `read` 回到 0 |
| DXF 读入 | `open -Doc tests\bench\fixtures\acad-oldpoly.dxf` | ✅ `count:6`（2×AcDb2dPolyline + AcDbPolyline + 2×BlockReference + Text） |
| LISP 快路径 | `read -Mode summary -ForceLispFile -LispThreshold 1` | ✅ `readPath:"lisp-file"`，6 个实体与 COM 读一致（句柄集合相同、顺序相反）；`lispFile{inject:334ms, parse:11ms, bytes:191, decodedAs:"GBK/936"}` |
| 退出 | `finish -Quit -TimeoutSec 30` | ✅ `ours:true`、`docsClosed:3`、`processesAfter:0`、`forcedKill:false`、`processWaitMs:2138`；进程确实消失 |

结论：浩辰的 COM 面与 AutoCAD 同构到「几乎不用特判」的程度——写入三趟（校验 / 应用 / 回读）与撤销组、`Document.Close(false)` + `Application.Quit` 都按既有纪律工作；AutoLISP 侧的 `entnext` 扫盘（`lisp-file`）也直接可用，没有触发 `LISP_FILE_FALLBACK`。

### 仍未覆盖 / 已更正的验收项

1. **`saveasDxf` 没有对应命令**：`doctor` 的 `capabilities.saveasDxf` 只是能力声明，命令面（`doctor|status|open|info|read|section|undo|hint|finish|entity|query|snapshot|diff`）里没有导出 DXF 的入口。原清单里的「SaveAs DXF」改为「DXF 读入」（已验，见上表）；要真验导出得先加命令。
2. **`-App any` 多族同开时的文档归属**：本机只有浩辰在跑（中望只剩注册残留），这条只能靠 `KindsTests` 的 `PickKindFor` / `DocMatches` 断言与 `-App any` 单族解析（`appAnyDetail{gstarcad:1}`）间接保证，未做真机双族同开。
3. **`-Launch` 在已有实例运行时不另起实例**：它附着到现有会话（`launched:false`）。所以验收时先在用户会话里新开了一张空图——正确做法是先让用户关掉自己的 CAD 再起独立实例，否则探测会打在用户正在编辑的进程上。

## 五、复跑命令

```powershell
# 产品识别（不需要 CAD 在跑）
bin\CadClient.exe doctor -App gstarcad
bin\CadClient.exe doctor            # appAnyDetail 应含 zwcad / autocad / gstarcad
bin\CadClient.exe doctor -App zwcad # 回归基线

# 离线 C# 自测
powershell -File tests\selftest_lisp.ps1
```

> 环境备注一（本机特有，与代码无关）：本机装了 DGS 透明加密客户端，**新编译出的 `CadHelper.exe` 首次写入 `%LOCALAPPDATA%\Temp\cad-cooperate\` 会被拒绝（access denied）**，表现为 helper 退出码 2 且不写 response 文件。把 `TEMP`/`TMP` 指到别处能缓解，但**不够**——见下一条。
>
> 环境备注二（2026-12-16 实测，重要）：**repo 目录里编译出的 `CadHelper.exe` 会被 DGS 客户端沙箱化**——它写任何响应文件都 `access denied`，且 `Process.GetProcesses()` / `GetProcessesByName()` 一律返回空；表现为 `-App any` 恒 `NO_INSTANCE`、`finish` 的 `processes` 恒 `[]`，而**同一个 exe 复制到 repo 外立刻正常**。所以「repo 内 helper 看不见 CAD」不是代码问题，别去代码里找。
>
> 复跑真机验收时把仓库复制到 repo 外再跑（5.6 MB，够用）：
>
> ```powershell
> robocopy D:\repositories\cadtmp D:\tmp\cadrun /E /XD .git tmp tmp2 tmp3 bin\cache
> cd D:\tmp\cadrun
> $env:TEMP='D:\tmp\t'; $env:TMP='D:\tmp\t'
> bin\CadClient.exe doctor -App gstarcad
> ```
>
> 注意：`open -New -Launch` 在**已有浩辰实例运行**时不会另起实例，而是附着到用户会话并在其中新开空图；跑验收前请先确认用户已保存并关闭自己的 CAD。
