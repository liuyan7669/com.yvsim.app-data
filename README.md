# App Data

Unity 2021.3 及以上版本的跨场景运行数据容器。每个具体类型保留一个实例，提供按类型存取、重置、移除、JSON 转换和 Inspector 编辑。文件、浏览器存储、云端传输与存档迁移由项目负责。

![Basic Usage 运行画面](Documentation~/BasicUsage.png)

## 安装与运行

推荐在 Unity 工程根目录执行以下命令，安装 App Data 1.0.0 和依赖。

```sh
openupm add com.yvsim.app-data@1.0.0
```

也可以在 Project Settings > Package Manager > Scoped Registries 添加 OpenUPM，URL 填 `https://package.openupm.com`，Scope 填 `com.yvsim`。在 Window > Package Manager > My Registries 中选择 [App Data](https://openupm.com/packages/com.yvsim.app-data/) 安装。

使用 Git 或本地安装时，先安装 [Inspector Groups](https://github.com/liuyan7669/com.yvsim.inspector-groups) 1.0.0 或兼容更新版。Unity 官方依赖为 `com.unity.modules.imgui` 1.0.0。在 Package Manager 的「+」菜单中，选择 Add package from git URL 并填写以下地址，或选 Add package from disk 并指定本包的 `package.json`。

```text
https://github.com/liuyan7669/com.yvsim.app-data.git#v1.0.0
```

通过菜单栏或 Hierarchy 右键的「Yvsim/框架/创建 AppData」创建专用根物体。启动场景只需一个，切换场景时保留它。重复实例会停用并销毁其所在物体，请勿把其他业务组件或子物体放在该根物体下。

AppData 在 Awake 登记。业务脚本一般在 Start 或以后从 Unity 主线程调用。未初始化时 `IsInitialized` 和 `IsBusy` 返回 false，其他入口需要已初始化的容器。脚本重编译后请重新进入 Play Mode。

### 可运行示例

另装 Unity UI（`com.unity.ugui`），导入 App Data > Samples > Basic Usage，打开 `AppDataDemo.unity`，点击 Play。17 个按钮覆盖数据管理、JSON 及取消。先试「Get 修改字段 → ToJson → ResetAll → FromJson」，再试「Remove → TryGet → GetOrCreate」。[查看全部操作](Samples~/Basic%20Usage/README.md)。

已有 10 个按钮的旧示例副本需要连同场景一起更新。备份自定义修改后重新导入 Basic Usage。示例采用内置字体与传统输入模块，核心包不依赖 Unity UI 或 TMP。

## 基本用法

```csharp
using System;
using System.Collections.Generic;
using UnityEngine;
using Yvsim.AppData;

[Serializable]
[AppDataMenu]
public sealed class Progress
{
    [Tooltip("已完成的步骤数量。")]
    public int completedSteps;

    [Tooltip("按完成顺序记录每一步的得分。")]
    public List<int> scores = new List<int>();
}

public sealed class AppDataExample : MonoBehaviour
{
    private void Start()
    {
        Progress progress = AppData.GetOrCreate<Progress>();
        progress.completedSteps = 3;
        progress.scores.Add(10);

        string json = AppData.ToJson<Progress>();
        AppData.Reset<Progress>();
        AppData.FromJson<Progress>(json);

        if (AppData.TryGet<Progress>(out var restored))
            Debug.Log(restored.completedSteps); // 3
    }
}
```

### 数据接口

| 接口 | 行为 |
| --- | --- |
| `IsInitialized`、`IsBusy` | 判断容器是否已登记、是否正忙。停用组件会结束分帧任务，重新启用后才能再启动 |
| `Count` | 当前已存类型数量 |
| `Set<T>(value)` | 存入原对象，已有同类型时整体替换 |
| `Get<T>()` | 返回实例本身，未存入返回 null。直接修改字段即可 |
| `TryGet<T>(out T value)` | 找到时返回 true，否则返回 false 并输出 null |
| `Contains<T>()` | 只查询，不创建 |
| `GetOrCreate<T>()` | 复用已有实例，缺失时用公开无参构造函数创建并存入 |
| `Remove<T>()` | 移除该类型。实际移除返回 true，不存在返回 false |
| `Clear()` | 移除全部类型，Count 变为 0 |
| `Reset<T>()` | 对已存在的类型执行 new T()，缺失时跳过 |
| `ResetAll()` | 保留全部类型，用公开无参构造函数重建。全部创建成功后才提交 |

整体替换、重置或还原后重新 Get。旧引用仍指向原对象。重置使用代码默认值，无法恢复 Inspector 中手动填写的初值。移除和清空只影响容器，对已导出的字符串及外部引用没有影响。

### 数据类型和 Inspector

根类型必须是带 `[Serializable]` 的具体、非泛型普通数据类。Set 的 T 必须等于对象实际类型。禁止 null、object、字符串、集合、系统类型、委托和 UnityEngine.Object 作为根对象。Set 不要求公开无参构造函数。已存入不代表所有字段均能转成 JSON。

使用 Inspector Groups 统一绘制。公开、可以用公开无参构造函数创建且带 `[AppDataMenu]` 的数据类才会出现在「添加数据」菜单中，子类需要单独标记。该标记不影响代码存取与 JSON。已添加类型不允许重复添加。编辑和移除支持撤销，编辑模式的改动需要保存场景或 Prefab。

## JSON 快照

| 接口 | 处理范围 |
| --- | --- |
| `ToJson()` | 同步返回全部数据的 JSON |
| `FromJson(json)` | 同步合并还原。只替换快照中存在的已知类型，其余保留原对象 |
| `ToJson<T>()` | 同步导出已登记的 T，使用相同外层格式 |
| `FromJson<T>(json)` | 只接受恰好一个匹配 T 的条目，其余类型保持不变 |
| `ToJsonAsync(...)` | 全量分帧导出，可选调用时复制快照 |
| `FromJsonAsync(json, ...)` | 全量分帧解析并合并还原，成功前仍可读取原对象 |

导入前先用 Set 或 GetOrCreate 登记需要还原的类型。未知类型、重复条目、格式错误、数值越界或无效空值路径会导致导入失败。单类型导出和还原要求 T 已存在。单类型快照也可以交给全量还原接口。

格式版本保持 1，保留程序集简单名、完整类型名、内层 JSON 和 nullPaths。支持有缩进的旧快照。缺失字段保留新对象的初始化值，多余字段忽略。创建对象时有无参构造函数就调用，没有则以未初始化对象填充字段。请避免在构造函数中修改外部状态。程序集、类型、字段名或结构变更后的旧数据迁移由项目负责。

序列化 public 或带 `[SerializeField]` 的实例字段，包括基类字段。属性、static、readonly、`[NonSerialized]` 不参与保存。支持基本数值、bool、char、字符串、枚举、普通可序列化对象和结构体、一维数组与 `List<T>`。保留 null 值和集合顺序。重复引用按值写入，还原后不保证对象身份相同。

拒绝字典（含 Hashtable）、其他集合、直接嵌套的集合、多维数组、指针、Unity 对象引用、object 或接口字段、委托、派生实例、嵌套 `[SerializeReference]`、同名序列化字段、循环引用、NaN 和 Infinity。嵌套集合可用普通类包裹。读写深度上限均为 128。仅导入可信的业务数据。

## 分帧与取消

```csharp
// 以下成员放在业务 MonoBehaviour 中，从 StartCoroutine(SaveAndRestore()) 启动。
private AppDataJsonOperation pending;

private System.Collections.IEnumerator SaveAndRestore()
{
    if (!AppData.IsInitialized || AppData.IsBusy) yield break;
    pending = AppData.ToJsonAsync();
    yield return pending;
    if (pending.Error != null)
    {
        Debug.LogWarning(pending.Error.Message);
        yield break;
    }

    string json = pending.Json;
    pending = AppData.FromJsonAsync(json, frameInterval: 1, chunkSize: 1024, budgetMs: 1f);
    yield return pending;
    if (pending.Error != null) Debug.LogWarning(pending.Error.Message);
}

public void CancelTransfer() => pending?.Cancel();
```

| 参数 | 默认值 | 含义 |
| --- | --- | --- |
| `frameInterval` | 1 | 相邻批次相隔的帧数，至少 1，不受 timeScale 影响 |
| `chunkSize` | 2048 | 每批最多执行的工作步数，至少 1。字段、元素、文本段都可能消耗多个步骤 |
| `budgetMs` | 1.5 | 每批的正有限毫秒预算。使用自定义预算时同时提供间隔和步数 |
| `captureSnapshot` | false | 仅导出可用。设为 true 会先同步复制参与 JSON 的字段，随后分帧导出副本 |

分帧操作从下一帧开始，达到步数或时间限制就让帧。原有显式传入的分块数量保持有效，省略时上限由 32 更新为 2048。预算在步骤间检查。大数组分配、对象创建、反射和最终字符串生成等操作可能超出预算，不保证所有设备无卡顿。

通过操作对象的 `IsDone`、`Progress`、`Error`、`Json` 读取结果。进度为单调估计值，单个大型类型也可更新。结束时进度为 1，仍需检查 Error。仅导出成功时 Json 有值。未初始化、冲突操作、停用时启动分帧任务或调度参数错误会直接抛出异常。数据转换错误记录在 Error 中。

同一时刻只运行一次转换。忙碌时可查询已有对象，Set、移除、重置、新建数据及其他转换会抛出 InvalidOperationException。取消、停用或销毁会立即结束未完成操作，Error 为 OperationCanceledException。重复调用 Cancel 安全。取消或者失败不会提交半份还原结果。

容器无法拦截业务脚本对已有对象的直接字段写入。默认导出或还原期间请保持原对象不变。若需要在导出期间继续修改原对象，请用 `AppData.ToJsonAsync(captureSnapshot: true)`。同步复制会额外占用当前帧时间与内存。还原期间修改原对象仍可能被成功提交的新对象覆盖。

## 测试

在测试工程的 Packages/manifest.json 的 `testables` 数组中加入 `com.yvsim.app-data` 并安装 Unity Test Framework。通过 Test Runner 运行 `Yvsim.AppData.Tests` 的 EditMode 和 PlayMode 测试。运行库和测试不依赖示例，导入示例后可按其说明单独验收交互。

## 许可证

本包代码与示例使用 [MIT License](LICENSE.md)。
