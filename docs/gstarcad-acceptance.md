# 浩辰CAD（GstarCAD）接入：产品识别与 COM 能力探测（2026-12-16）

> 起因：本机装了浩辰CAD 2025，但工具只认中望 / AutoCAD，`-App any` 与 `doctor` 完全看不到它。
> 环境：浩辰CAD 2025，`F:\浩辰CAD 2025\gcad.exe`；同机另有中望 Classic 16、中望 2025 的注册残留。
> 结论：**产品识别、ProgID 发现、标签反推、COM 能力探测全部通过**；**图纸读写/撤销/LISP 快路径尚未实机验收**（见 §四）。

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

## 三、实现（4 个文件 + 文档）

| 位置 | 改动 |
|---|---|
| `scripts/helper/ProductRegistry.cs` | 抽出 `Discover(progIdRoot, labelPrefix)`；新增 `GstarCadProducts()`（枚举 `GStarCAD.Application*`）；`LabelFromExe` 增加 `浩辰CAD/GstarCAD + 年份` 两条正则；`LabelFromClsid` 两个族都查 |
| `scripts/helper/Cad.cs` | `KnownProducts` 增 `gstarcad` 分支（注册表驱动 + 2025 兜底）；`UnversionedProgId` → `GStarCAD.Application`；`ProductFromClsid` 增 `{69bce549-…}`；`ClassifyProcess` 按 `gcad.exe` / `浩辰` 识别；`DetectRunning` 进程名 `gcad`；`ProductName` 反推标签；`SameProduct` 同族判定；新增 `Families[]` 与 `NormalizeKind()`；`DetectRunningBoth` / `ResolveAnyKind` / `AttachFor` 从"两族硬编码"改成"按 `Families[]` 遍历" |
| `scripts/helper/Procs.cs` | `Family()` 三分支（`acad` / `gcad` / `zwcad`），`any` 时三族都扫 |
| `scripts/helper/Commands.cs` | `doctor` 的 `appAnyDetail` 由 `ResolveAnyKind` 驱动，自动多出 `gstarcad`；`-App` 提示文案补 `gstarcad` |
| `SKILL.md` | 适用面、产品选择表（新增浩辰行与多族歧义行）、`AMBIGUOUS_PRODUCT` 说明 |

设计取舍：没有为浩辰复制一套 `KnownProducts/DetectRunning/Attach` 分支，而是把"产品族"抽成 `Cad.Families[]` 数组 + `NormalizeKind()` 别名归一（`gcad` / `浩辰` / `浩辰cad` → `gstarcad`）。以后再加一族（BricsCAD 等）只需：`Families` 加一项、`KnownProducts` 加分支、`ClassifyProcess` 加识别、`Procs.Family` 加 needle。

## 四、**未**验收的部分（重要）

按项目铁律「对用户正在编辑的图纸只读；起实例类测试只在自己 launch 的空图上做」，本次**没有启动任何 CAD**，因此以下未经验证：

- `open -Doc x.dwg -App gstarcad` 的附着；`read` / `query` / `info`
- `entity` 写入 + 回读校验 + `undo -Token`
- `SaveAs` DXF（`saveasDxf`）
- LISP 快路径（`LispScan` / `LispTemplate` 在浩辰的 AutoLISP 子集上是否逐条可用）；失败会走既有的 `LISP_FILE_FALLBACK` 回退 COM，不会静默出错
- `finish` 对浩辰实例的 `-Quit` 语义（浩辰是否像 AutoCAD 一样支持 `Application.Quit` 后正常退出）

验收方式（待做）：`open -New -App gstarcad` 起一张空图 → `entity` add line/circle/text → 回读 → `undo` → `finish -Quit`（只退本次 launch 的实例）。**必须在用户知情、且用户自己的图纸已保存的情况下进行。**

## 五、复跑命令

```powershell
# 产品识别（不需要 CAD 在跑）
bin\CadClient.exe doctor -App gstarcad
bin\CadClient.exe doctor            # appAnyDetail 应含 zwcad / autocad / gstarcad
bin\CadClient.exe doctor -App zwcad # 回归基线

# 离线 C# 自测
powershell -File tests\selftest_lisp.ps1
```

> 环境备注（本机特有，与代码无关）：本机装了 DGS 透明加密客户端，**新编译出的 `CadHelper.exe` 首次写入 `%LOCALAPPDATA%\Temp\cad-cooperate\` 会被拒绝（access denied）**，表现为 helper 退出码 2 且不写 response 文件。绕过办法是把 `TEMP`/`TMP` 指到别处再跑，例如 `set TEMP=D:\tmp&& bin\CadClient.exe doctor`。已在安装版上复现，与本改动无关。
