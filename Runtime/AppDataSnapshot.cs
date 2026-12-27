using System;
using System.Collections;
using System.Collections.Generic;
using System.Runtime.Serialization;

namespace Yvsim.AppData
{
    /// <summary>仅处理运行数据的 JSON 格式，不接触存储。</summary>
    internal static class AppDataSnapshot
    {
        internal static string TypeId(Type type)
        {
            return type.Assembly.GetName().Name + ":" + type.FullName;
        }

        // 仅由显式要求快照的调用使用。复制参与 JSON 的字段，保留不可变字符串，不执行业务构造函数。
        internal static List<object> Capture(List<object> data)
        {
            var copy = new List<object>(data.Count);
            var types = new HashSet<Type>();
            var ancestors = new List<object>();
            foreach (var item in data)
            {
                if (item == null) throw new InvalidOperationException("数据列表存在空项。");
                AppDataJson.ValidateType(item.GetType(), types);
                copy.Add(Copy(item, item.GetType(), ancestors));
            }
            return copy;
        }

        private static object Copy(object value, Type type, List<object> ancestors)
        {
            if (ancestors.Count > AppDataJson.MaxDepth)
                throw new NotSupportedException("数据嵌套层数超过 128。");
            if (value == null) return null;
            if (type != value.GetType()) throw new NotSupportedException("不支持派生实例：" + type.FullName);
            if (type.IsPrimitive || type.IsEnum || value is string) return value;
            if (ancestors.Exists(parent => ReferenceEquals(parent, value)))
                throw new NotSupportedException("数据包含循环引用。");
            ancestors.Add(value);
            object result;
            if (value is IList items)
            {
                Type element = type.IsArray ? type.GetElementType() : type.GetGenericArguments()[0];
                IList list = type.IsArray ? Array.CreateInstance(element, items.Count) : (IList)Activator.CreateInstance(type);
                for (int i = 0; i < items.Count; i++)
                {
                    object item = Copy(items[i], element, ancestors);
                    if (type.IsArray) list[i] = item;
                    else list.Add(item);
                }
                result = list;
            }
            else
            {
                result = FormatterServices.GetUninitializedObject(type);
                foreach (var field in AppDataJson.Fields(type))
                    field.SetValue(result, Copy(field.GetValue(value), field.FieldType, ancestors));
            }
            ancestors.RemoveAt(ancestors.Count - 1);
            return result;
        }

        internal static string Serialize(List<object> values)
        {
            var writer = new AppDataJsonWriter();
            // 同步导出一次跑完同一套写入步骤，不还原、不比较。
            foreach (int step in writer.Write(values, null)) { }
            return writer.Output.ToString();
        }

        internal static List<object> Deserialize(string json, List<object> current, bool single = false)
        {
            var reader = new AppDataJsonReader();
            foreach (int step in reader.Read(json, current, null, single)) { }
            return reader.Result;
        }
    }
}
