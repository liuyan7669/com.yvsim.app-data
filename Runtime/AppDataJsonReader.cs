using System;
using System.Collections.Generic;
using System.IO;

namespace Yvsim.AppData
{
    /// <summary>分步解析数据快照，只生成临时对象，成功前不修改 AppData 当前保管的对象。</summary>
    internal sealed class AppDataJsonReader
    {
        internal List<object> Result { get; private set; }

        internal IEnumerable<int> Read(string json, List<object> current, AppDataJsonOperation operation, bool single = false)
        {
            var parser = new AppDataJsonParser(json);
            foreach (int step in parser.Read())
            {
                Progress(operation, 0.2f * parser.Position / json.Length);
                yield return step;
            }
            var document = parser.Value as Dictionary<string, object>;
            if (document == null || !(Get(document, "formatVersion") is AppDataJsonParser.Number version)
                || version.Text != "1" || !(Get(document, "entries") is List<object> entries))
                throw new InvalidDataException("不支持的运行数据 JSON 格式。");

            if (single && entries.Count != 1)
                throw new InvalidDataException("单类型导入要求恰好包含一个匹配的条目。");
            var known = new Dictionary<string, int>();
            for (int index = 0; index < current.Count; index++)
            {
                if (current[index] == null) throw new InvalidDataException("当前数据列表存在空项。");
                string id = AppDataSnapshot.TypeId(current[index].GetType());
                if (known.ContainsKey(id)) throw new InvalidDataException("当前数据类型重复：" + id);
                known.Add(id, index);
                yield return 0;
            }
            var replacement = new List<object>(current);
            var ids = new HashSet<string>();
            var checkedTypes = new HashSet<Type>();
            for (int index = 0; index < entries.Count; index++)
            {
                var entry = entries[index] as Dictionary<string, object>;
                string id = entry == null ? null : Get(entry, "type") as string;
                if (string.IsNullOrEmpty(id) || !ids.Add(id)) throw new InvalidDataException("JSON 数据类型缺失或重复。");
                if (!known.TryGetValue(id, out int target)) throw new InvalidDataException("请先注入 JSON 对应的数据类型：" + id);
                Type type = current[target].GetType();
                AppDataJson.ValidateType(type, checkedTypes);
                string dataJson = Get(entry, "json") as string;
                var dataParser = new AppDataJsonParser(dataJson);
                foreach (int step in dataParser.Read(type))
                {
                    Progress(operation, 0.2f + 0.8f * (index + 0.9f * dataParser.Position / dataJson.Length) / entries.Count);
                    yield return step;
                }
                object restored = dataParser.Value;
                if (restored == null) throw new InvalidDataException("运行数据必须是 JSON 对象：" + id);
                object paths = Get(entry, "nullPaths");
                if (paths != null)
                {
                    if (!(paths is List<object> nullPaths)) throw new InvalidDataException("空值位置需要是字符串数组。");
                    foreach (object item in nullPaths)
                    {
                        if (!(item is string path) || string.IsNullOrEmpty(path)) throw new InvalidDataException("JSON 数据中的空值路径不合法。");
                        string[] segments = path.Split('/');
                        if (segments.Length > AppDataJson.MaxDepth) throw new InvalidDataException("空值路径的嵌套层数超过 128。");
                        AppDataJson.RestoreNullAt(restored, segments, 0);
                        yield return 0;
                    }
                }
                // 同时检查缺失字段的初始值，防止它们带入循环引用、派生实例或非有限数字。
                foreach (int step in AppDataJson.ValidateValue(restored, new List<object>())) yield return step;
                replacement[target] = restored;
                Progress(operation, 0.2f + 0.8f * (index + 1f) / entries.Count);
                yield return 0;
            }
            Result = replacement;
        }

        private static object Get(Dictionary<string, object> members, string name)
        {
            members.TryGetValue(name, out object result);
            return result;
        }

        private static void Progress(AppDataJsonOperation operation, float progress)
        {
            if (operation != null) operation.Progress = Math.Max(operation.Progress, Math.Min(progress, 0.99f));
        }
    }
}
