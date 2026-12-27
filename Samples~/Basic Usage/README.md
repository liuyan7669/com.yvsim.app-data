# App Data 基础示例

安装 Unity UI（`com.unity.ugui`），在 Package Manager 的 App Data > Samples 中导入 Basic Usage。双击 `AppDataDemo.unity` 后点击 Play。场景已包含独立的 AppData 根对象、Canvas、相机和 EventSystem。使用传统输入模块，Active Input Handling 选择 Input Manager (Old) 或 Both。

示例自动存入 QuizData 和 EquipmentData。左边 17 个按钮操作数据，右边显示当前类型数、答题和设备数据及最近使用的 JSON。下方显示结果和转换进度。示例使用 Unity 内置字体，不依赖 TMP。目标系统需要可显示中文的字体。

## 操作路径

| 目的 | 依次点击 | 预期效果 |
| --- | --- | --- |
| 取值与替换 | Set 存入初值 → Contains → Get 修改字段 → Set 替换答题数据 | 答对数变为 10/20，设备数据保留刚添加的列表项 |
| 移除与重建 | Remove → TryGet → GetOrCreate | 类型数变为 1，查询返回 false，重新创建后类型数回到 2 |
| 重置与清空 | Get 修改字段 → Reset → ResetAll → Clear | 第一步重置只影响答题，第二步重置全部已存类型，清空后 Count 为 0 |
| 全部数据 | Set 存入初值 → Get 修改字段 → ToJson → ResetAll → FromJson | 答题和三种列表一起还原 |
| 单类型快照 | Set 存入初值 → ToJson<T> → Get 修改字段 → FromJson<T> | 只有 QuizData 回到导出时的数值，设备列表保留新增项 |
| 分帧处理 | ToJsonAsync → 等待完成 → ResetAll → FromJsonAsync | 转换时 IsBusy 为 true，进度在下方更新，结束后恢复操作 |
| 取消操作 | Get 修改字段 → FromJsonAsync → Cancel | 须先有全量快照。导入取消后保留当前数据，可以再次还原 |

EquipmentData 提供 `List<int>`、`List<string>` 和 `List<QuizData>`。单类型与全量 JSON 分开保存在示例脚本中，退出运行后消失。Clear 只清除容器数据。清空后若想导入已有快照，先点击「Set 存入初值」登记类型。

为方便观察进度和取消，示例刻意把批次设小，并启用导出快照。实际项目可直接调用 `AppData.ToJsonAsync()` 和 `AppData.FromJsonAsync(json)` 使用默认调度，详见包根目录 README。
