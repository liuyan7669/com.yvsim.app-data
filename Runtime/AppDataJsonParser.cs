using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.Serialization;
using System.Globalization;
using System.IO;
using System.Text;

namespace Yvsim.AppData
{
    /// <summary>按小步读取 JSON；对象、数组元素和每段最多 128 字符的文本都会交还控制权。</summary>
    internal sealed class AppDataJsonParser
    {
        internal sealed class Number
        {
            internal readonly string Text;
            internal Number(string text) { Text = text; }
        }

        private readonly string json;
        internal int Position { get; private set; }
        internal object Value { get; private set; }

        internal AppDataJsonParser(string json)
        {
            if (string.IsNullOrEmpty(json)) throw new InvalidDataException("JSON 内容不能为空。");
            this.json = json;
        }

        internal IEnumerable<int> Read(Type target = null)
        {
            foreach (int step in ReadValue(0, target)) yield return step;
            foreach (int step in WhiteSpace()) yield return step;
            if (Position != json.Length) throw Invalid("末尾存在多余内容");
        }

        private IEnumerable<int> ReadValue(int depth, Type target)
        {
            if (depth > AppDataJson.MaxDepth) throw Invalid("嵌套层数超过 128");
            yield return 0;
            foreach (int step in WhiteSpace()) yield return step;
            char token = Peek();
            // 外层格式允许任意字段顺序。内层在读取时直接填充已知类型，不保留整棵中间树。
            if (target != null && token != 'n')
            {
                bool sequence = target.IsArray || target.IsGenericType;
                bool numeric = target.IsEnum || target.IsPrimitive && target != typeof(bool);
                bool valid = sequence ? token == '[' : target == typeof(string) ? token == '"'
                    : target == typeof(bool) ? token == 't' || token == 'f'
                    : numeric ? token == '-' || Digit(token) : token == '{';
                if (!valid) throw Invalid("字段类型不匹配：" + target.FullName);
            }
            if (token == '{')
            {
                Position++;
                var members = target == null ? new Dictionary<string, object>(StringComparer.Ordinal) : null;
                var names = target == null ? null : new HashSet<string>(StringComparer.Ordinal);
                object instance = target == null ? null : CreateInstance(target);
                if (target != null && instance == null) throw Invalid("无法创建 " + target.FullName);
                foreach (int step in WhiteSpace()) yield return step;
                if (Peek() != '}')
                {
                    while (true)
                    {
                        foreach (int step in WhiteSpace()) yield return step;
                        foreach (int step in ReadString()) yield return step;
                        string name = (string)Value;
                        foreach (int step in WhiteSpace()) yield return step;
                        Take(':');
                        FieldInfo field = null;
                        if (target != null)
                        {
                            if (!names.Add(name)) throw Invalid("字段重复：" + name);
                            foreach (var candidate in AppDataJson.Fields(target))
                                if (candidate.Name == name) { field = candidate; break; }
                        }
                        else if (members.ContainsKey(name)) throw Invalid("字段重复：" + name);
                        foreach (int step in ReadValue(depth + 1, field?.FieldType)) yield return step;
                        if (members != null) members.Add(name, Value);
                        else if (field != null) field.SetValue(instance, Value);
                        foreach (int step in WhiteSpace()) yield return step;
                        if (Peek() != ',') break;
                        Position++;
                    }
                }
                Take('}');
                Value = instance ?? members;
            }
            else if (token == '[')
            {
                Position++;
                Type element = target == null ? null : target.IsArray ? target.GetElementType() : target.GetGenericArguments()[0];
                IList items = target == null ? (IList)new List<object>()
                    : target.IsArray ? new ArrayList() : (IList)Activator.CreateInstance(target);
                foreach (int step in WhiteSpace()) yield return step;
                if (Peek() != ']')
                {
                    while (true)
                    {
                        foreach (int step in ReadValue(depth + 1, element)) yield return step;
                        items.Add(Value);
                        foreach (int step in WhiteSpace()) yield return step;
                        if (Peek() != ',') break;
                        Position++;
                    }
                }
                Take(']');
                Value = items is ArrayList array ? (object)array.ToArray(element) : items;
            }
            else if (token == '"')
            {
                foreach (int step in ReadString()) yield return step;
            }
            else if (token == 't') { Literal("true"); Value = true; }
            else if (token == 'f') { Literal("false"); Value = false; }
            else if (token == 'n')
            {
                if (target != null && target.IsValueType) throw Invalid("值类型字段不能为 null。");
                Literal("null");
                Value = null;
            }
            else
            {
                int start = Position;
                if (Peek() == '-') Position++;
                if (Peek() == '0') Position++;
                else
                {
                    if (!Digit(Peek())) throw Invalid("需要合法的 JSON 值");
                    while (Digit(Peek()))
                    {
                        Position++;
                        if (Position - start > 128) throw Invalid("数字过长");
                    }
                }
                if (Peek() == '.')
                {
                    Position++;
                    if (!Digit(Peek())) throw Invalid("小数点后缺少数字");
                    while (Digit(Peek()))
                    {
                        Position++;
                        if (Position - start > 128) throw Invalid("数字过长");
                    }
                }
                if (Peek() == 'e' || Peek() == 'E')
                {
                    Position++;
                    if (Peek() == '+' || Peek() == '-') Position++;
                    if (!Digit(Peek())) throw Invalid("指数缺少数字");
                    while (Digit(Peek()))
                    {
                        Position++;
                        if (Position - start > 128) throw Invalid("数字过长");
                    }
                }
                string text = json.Substring(start, Position - start);
                Value = target == null ? new Number(text) : ConvertNumber(text, target);
            }
        }

        // 仅对已登记的类型及其声明字段创建实例。避免 Unity 原生序列化器限制 64 位枚举。
        private static object CreateInstance(Type type)
        {
            if (type.IsValueType || type.GetConstructor(BindingFlags.Public | BindingFlags.NonPublic |
                    BindingFlags.Instance, null, Type.EmptyTypes, null) != null)
                return Activator.CreateInstance(type, true);
            return FormatterServices.GetUninitializedObject(type);
        }

        private static object ConvertNumber(string text, Type type)
        {
            Type target = type.IsEnum ? Enum.GetUnderlyingType(type) : type == typeof(char) ? typeof(ushort) : type;
            try
            {
                object converted = Convert.ChangeType(text, target, CultureInfo.InvariantCulture);
                if (converted is float single && (float.IsNaN(single) || float.IsInfinity(single))
                    || converted is double real && (double.IsNaN(real) || double.IsInfinity(real)))
                    throw new OverflowException();
                if (type.IsEnum) return Enum.ToObject(type, converted);
                return type == typeof(char) ? (object)(char)(ushort)converted : converted;
            }
            catch (Exception error) when (error is FormatException || error is OverflowException)
            {
                throw new InvalidDataException("JSON 数字超出范围或不能转换为 " + type.FullName + "。", error);
            }
        }

        private IEnumerable<int> ReadString()
        {
            Take('"');
            var text = new StringBuilder();
            int count = 0;
            while (true)
            {
                if (Position >= json.Length) throw Invalid("字符串没有结束引号");
                int start = Position;
                int limit = Math.Min(json.Length - start, 128 - count);
                while (Position - start < limit && json[Position] >= 32 && json[Position] != '"' && json[Position] != '\\')
                    Position++;
                if (Position > start)
                {
                    text.Append(json, start, Position - start);
                    count += Position - start;
                    if (count == 128) { count = 0; yield return 0; }
                    continue;
                }
                char character = json[Position++];
                if (character == '"') break;
                if (character < 32) throw Invalid("字符串中存在未转义的控制字符");
                if (character == '\\')
                {
                    if (Position >= json.Length) throw Invalid("转义字符不完整");
                    switch (json[Position++])
                    {
                        case '"': character = '"'; break;
                        case '\\': character = '\\'; break;
                        case '/': character = '/'; break;
                        case 'b': character = '\b'; break;
                        case 'f': character = '\f'; break;
                        case 'n': character = '\n'; break;
                        case 'r': character = '\r'; break;
                        case 't': character = '\t'; break;
                        case 'u':
                            if (Position + 4 > json.Length || !ushort.TryParse(json.Substring(Position, 4), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out ushort code))
                                throw Invalid("Unicode 转义需要四位十六进制数字");
                            character = (char)code;
                            Position += 4;
                            break;
                        default: throw Invalid("不支持的转义字符");
                    }
                }
                text.Append(character);
                if (++count == 128) { count = 0; yield return 0; }
            }
            Value = text.ToString();
            yield return 0;
        }

        private IEnumerable<int> WhiteSpace()
        {
            int count = 0;
            while (Peek() == ' ' || Peek() == '\t' || Peek() == '\r' || Peek() == '\n')
            {
                Position++;
                if (++count == 128) { count = 0; yield return 0; }
            }
        }

        private char Peek() { return Position < json.Length ? json[Position] : '\0'; }
        private static bool Digit(char value) { return value >= '0' && value <= '9'; }
        private void Take(char expected)
        {
            if (Peek() != expected) throw Invalid("需要字符 " + expected);
            Position++;
        }

        private void Literal(string text)
        {
            if (Position + text.Length > json.Length || string.CompareOrdinal(json, Position, text, 0, text.Length) != 0)
                throw Invalid("需要 " + text);
            Position += text.Length;
        }

        private InvalidDataException Invalid(string reason)
        {
            return new InvalidDataException("JSON 解析失败，字符位置 " + Position + "：" + reason + "。");
        }
    }
}
