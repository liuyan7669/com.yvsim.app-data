using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace Yvsim.AppData.Samples
{
    /// <summary>通过场景按钮演示存取、移除、快照和取消。快照只保存在示例内存中。</summary>
    public sealed class AppDataBasicUsage : MonoBehaviour
    {
        [Tooltip("显示当前类型数量和两类数据的实际内容。")]
        [SerializeField] private Text dataText;
        [Tooltip("显示最近操作、分帧进度或失败原因。")]
        [SerializeField] private Text resultText;
        [Tooltip("显示最近一次成功导出的完整或单类型 JSON。")]
        [SerializeField] private Text jsonText;
        [Tooltip("转换期间禁用数据操作，取消按钮独立于此区域。")]
        [SerializeField] private CanvasGroup buttons;
        [Tooltip("只在示例自己的分帧操作尚未完成时可用。")]
        [SerializeField] private Button cancelButton;

        private string json;
        private string quizJson;
        private AppDataJsonOperation pending;

        private void Start()
        {
            if (!AppData.IsInitialized)
            {
                buttons.interactable = false;
                resultText.text = "请在场景中启用 AppData。";
                return;
            }
            SetData();
        }

        public void SetData()
        {
            AppData.Set(new QuizData());
            AppData.Set(new EquipmentData());
            ShowState("已存入两类初始数据。");
        }

        public void CheckData()
        {
            ShowState($"Contains    QuizData = {AppData.Contains<QuizData>()}    EquipmentData = {AppData.Contains<EquipmentData>()}");
        }

        public void TryRead()
        {
            ShowState(AppData.TryGet<QuizData>(out var quiz)
                ? $"TryGet 成功，答对 {quiz.correctAnswerCount} 题。" : "TryGet 返回 false，未创建数据。");
        }

        public void CreateQuiz()
        {
            bool existed = AppData.Contains<QuizData>();
            AppData.GetOrCreate<QuizData>();
            ShowState(existed ? "复用原有答题数据。" : "已创建默认答题数据。");
        }

        public void ModifyData()
        {
            if (!AppData.TryGet<QuizData>(out var quiz) || !AppData.Contains<EquipmentData>())
            {
                ShowState("缺少数据，请先点击 Set。");
                return;
            }
            quiz.correctAnswerCount = Mathf.Min(quiz.questionCount, quiz.correctAnswerCount + 1);
            EquipmentData equipment = AppData.Get<EquipmentData>();
            equipment.inspectionCompleted = true;
            equipment.listint.Add(equipment.listint.Count + 1);
            equipment.liststring.Add("新设备");
            equipment.listQuizData.Add(new QuizData { questionCount = 5, correctAnswerCount = 2 });
            ShowState("已通过原对象修改答题数据和三种列表。");
        }

        public void ReplaceData()
        {
            AppData.Set(new QuizData { questionCount = 20, correctAnswerCount = 10 });
            ShowState("已整体替换答题数据，设备数据保持原状。");
        }

        public void ResetQuiz()
        {
            AppData.Reset<QuizData>();
            ShowState("仅重置已有的答题数据。");
        }

        public void ResetAll()
        {
            AppData.ResetAll();
            ShowState("已重置全部已存类型。");
        }

        public void RemoveQuiz()
        {
            ShowState(AppData.Remove<QuizData>() ? "已移除答题数据。" : "没有可移除的答题数据。");
        }

        public void ClearData()
        {
            AppData.Clear();
            ShowState("已移除所有类型，示例保留导出的 JSON。点击 Set 后可以还原。");
        }

        public void ExportJson()
        {
            jsonText.text = json = AppData.ToJson();
            ShowState("已导出全部已存类型。");
        }

        public void ExportQuiz()
        {
            if (!AppData.Contains<QuizData>()) { ShowState("请先创建答题数据。"); return; }
            jsonText.text = quizJson = AppData.ToJson<QuizData>();
            ShowState("已单独导出 QuizData，保留之前的全量快照。");
        }

        public void ImportQuiz()
        {
            if (quizJson == null) { ShowState("请先单独导出 QuizData。"); return; }
            if (!AppData.Contains<QuizData>()) { ShowState("请先点击 GetOrCreate。"); return; }
            AppData.FromJson<QuizData>(quizJson);
            jsonText.text = quizJson;
            ShowState("已单独还原 QuizData，其他类型保持原状。");
        }

        private bool CanImport()
        {
            if (json == null) { ShowState("请先导出全部数据。"); return false; }
            return true;
        }

        public void ImportJson()
        {
            if (!CanImport()) return;
            try { AppData.FromJson(json); }
            catch (System.IO.InvalidDataException error) { ShowState(error.Message); return; }
            jsonText.text = json;
            ShowState("已按全量快照合并还原。");
        }

        // 示例刻意使用很小的批次，方便观察进度与主动取消。业务中可直接使用默认参数。
        public void ExportJsonAsync() => Watch(AppData.ToJsonAsync(captureSnapshot: true, frameInterval: 3, chunkSize: 1), true);

        public void ImportJsonAsync()
        {
            if (CanImport()) Watch(AppData.FromJsonAsync(json, 2, 2), false);
        }

        private void Watch(AppDataJsonOperation operation, bool exporting)
        {
            pending = operation;
            buttons.interactable = false;
            if (cancelButton) cancelButton.interactable = true;
            StartCoroutine(WaitForResult(operation, exporting));
        }

        private IEnumerator WaitForResult(AppDataJsonOperation operation, bool exporting)
        {
            while (!operation.IsDone)
            {
                resultText.text = $"{(exporting ? "导出" : "还原")}中    {operation.Progress:P0}    IsBusy = {AppData.IsBusy}";
                yield return null;
            }
            if (pending != operation) yield break;
            Unlock();
            if (operation.Error != null) { ShowState(operation.Error.Message); yield break; }
            if (exporting) json = operation.Json;
            jsonText.text = json;
            ShowState(exporting ? "分帧导出完成。" : "分帧还原完成。");
        }

        public void CancelOperation()
        {
            pending?.Cancel();
        }

        private void OnDisable()
        {
            if (pending == null) return;
            pending.Cancel();
            Unlock();
        }

        private void Unlock()
        {
            pending = null;
            if (buttons) buttons.interactable = true;
            if (cancelButton) cancelButton.interactable = false;
        }

        private void ShowState(string message)
        {
            var quiz = AppData.Get<QuizData>();
            var equipment = AppData.Get<EquipmentData>();
            dataText.text = $"Count = {AppData.Count}    IsBusy = {AppData.IsBusy}\n"
                + (quiz == null ? "QuizData：未存入\n" : $"QuizData：答对 {quiz.correctAnswerCount} / {quiz.questionCount}\n")
                + (equipment == null ? "EquipmentData：未存入" :
                    $"EquipmentData：{equipment.equipmentName}    检查完成 {equipment.inspectionCompleted}\n"
                    + $"整数：{string.Join(", ", equipment.listint)}    设备：{string.Join(", ", equipment.liststring)}\n"
                    + $"答对 / 总数：{string.Join(", ", equipment.listQuizData.ConvertAll(item => item.correctAnswerCount + "/" + item.questionCount))}");
            resultText.text = message;
        }
    }
}
