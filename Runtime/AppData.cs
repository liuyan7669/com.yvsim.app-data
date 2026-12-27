using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace Yvsim.AppData
{
    /// <summary>统一保管运行中的数据，提供存入、取出、重置和 JSON 转换，不负责保存文件。</summary>
    /// <remarks>把组件放在启动场景的独立根物体上，全局只保留一个，切换场景后仍可使用。业务在 Start 或之后从主线程调用；AppData 未初始化时调用会抛出异常。数据类是普通 C# 类，不需要挂到物体上。</remarks>
    [AddComponentMenu("Yvsim/框架/AppData")]
    [Yvsim.InspectorGroups.HideScript]
    [DefaultExecutionOrder(-1000)]
    [DisallowMultipleComponent]
    public sealed class AppData : MonoBehaviour
    {
        /// <summary>当前正在使用的唯一 AppData 组件。</summary>
        private static AppData instance;

        /// <summary>当前保管的数据，每个具体类型只保留一份，可通过 Set 存入或在 Inspector 中添加。</summary>
        [Tooltip("本次运行的数据，每种具体类型一份；业务可通过 Set 主动注入。")]
        [SerializeReference] private List<object> data = new List<object>();

        private const int DefaultBatch = 2048;
        private const float DefaultBudget = 1.5f;
        private AppDataJsonOperation active;
        private bool updating;
        private readonly Dictionary<Type, int> indices = new Dictionary<Type, int>();

        /// <summary>是否已有完成 Awake 的容器。未初始化时可安全查询。</summary>
        public static bool IsInitialized => instance != null;

        /// <summary>容器正在执行分帧转换或同步更新时为真。此时只应读取已有数据。</summary>
        public static bool IsBusy => instance != null && instance.Busy;

        /// <summary>已存入的数据类型数，未初始化时抛出异常。</summary>
        public static int Count => RequireInstance().data.Count;

        private bool Busy => updating || active != null && !active.IsDone;

        // SerializeReference 列表仍是唯一数据源。Inspector、撤销或反序列化后重新建立索引。
        private void OnValidate() => indices.Clear();

        private int Index(Type type)
        {
            if (indices.TryGetValue(type, out int index) && index < data.Count && data[index]?.GetType() == type)
                return index;
            for (int i = 0; i < data.Count; i++)
            {
                if (data[i]?.GetType() != type) continue;
                indices[type] = i;
                return i;
            }
            return -1;
        }

        private static AppData Writable()
        {
            AppData owner = RequireInstance();
            if (owner.Busy)
                throw new InvalidOperationException("AppData 正在更新或转换数据，请等待完成或取消当前操作后重试。");
            return owner;
        }

        /// <summary>登记当前组件并让物体跨场景保留；如果已有 AppData，就停用并销毁这个重复物体。</summary>
        private void Awake()
        {
            if (instance != null && instance != this)
            {
                gameObject.SetActive(false);
                Destroy(gameObject);
                return;
            }
            instance = this;
            DontDestroyOnLoad(gameObject);
        }

        /// <summary>存入一份数据；已有同类型数据时，用传入的新对象整体替换。</summary>
        /// <typeparam name="T">带 Serializable 标记的具体普通数据类，例如 QuizData；不要用 object 或父类代替。</typeparam>
        /// <param name="value">要存入的数据对象，例如 new QuizData()，不能为 null，实际类型必须与 T 一致。</param>
        /// <remarks>保管的是传入的对象本身，不会复制一份，也不会自动保存文件。整体替换后，之前取出的旧对象不会变成新对象，需要重新 Get。</remarks>
        public static void Set<T>(T value) where T : class
        {
            AppData owner = Writable();
            const string typeHelp = "支持：带 [Serializable] 的具体、非泛型普通数据类，例如 Set(new QuizData())；T 必须与对象实际类型一致。\n"
                + "不支持直接存入：null、字符串、数组、List/Dictionary 等泛型类、GameObject/Component/ScriptableObject 等 Unity 对象、委托，以及未标记 [Serializable] 的类。\n"
                + "List 不能直接 Set（如 Set(new List<int>())），但普通数据类中的 List<int>、List<string>、List<普通数据类> 等字段受支持，元素类型也须可序列化。\n"
                + "int、float、bool、字符串、一维数组等也可作为数据类字段；JSON 转换不支持字典、直接嵌套容器、Unity 对象引用、多态字段和循环引用。\n"
                + "Set 不要求 [AppDataMenu]，也不要求公开无参构造函数；后者用于面板创建和重置。";
            if (value == null)
                throw new ArgumentNullException(nameof(value), $"Set 失败：T = {typeof(T).FullName}，传入对象 = null。请先创建数据对象再存入。\n{typeHelp}");
            Type type = typeof(T);
            Type actualType = value.GetType();
            if (actualType != type || !AppDataJson.IsDataClass(type))
            {
                string reason;
                if (actualType != type)
                    reason = "泛型 T 与对象实际类型不一致，请使用具体数据类型，不要用 object、接口或父类代替。";
                else if (value is UnityEngine.Object)
                    reason = "传入的是 Unity 对象，请先把需要的数据整理到普通数据类中。";
                else if (value is Delegate)
                    reason = "传入的是委托，不能作为数据对象存入。";
                else if (type == typeof(object) || type == typeof(string) || type.IsArray || type.IsGenericType || value is IEnumerable)
                    reason = "传入的是 object、字符串、集合或泛型对象，请用一个普通数据类包裹这些字段。";
                else
                    reason = "请使用带 [Serializable] 的普通业务数据类。";
                throw new ArgumentException($"Set 失败：T = {type.FullName}，对象实际类型 = {actualType.FullName}。\n原因：{reason}\n{typeHelp}", nameof(value));
            }
            int index = owner.Index(type);
            if (index < 0)
                owner.data.Add(value);
            else
                owner.data[index] = value;
        }

        /// <summary>检查是否已经存入某一类数据，不会创建数据。</summary>
        /// <typeparam name="T">要检查的具体数据类，例如 QuizData。</typeparam>
        /// <returns>已经存入返回 true，没有存入返回 false。</returns>
        public static bool Contains<T>() where T : class
        {
            return RequireInstance().Index(typeof(T)) >= 0;
        }

        /// <summary>取出当前数据对象，可以直接修改它的字段；没有这类数据时返回 null。</summary>
        /// <typeparam name="T">要取出的具体数据类，与 Set 时使用的类型一致。</typeparam>
        /// <returns>当前数据对象本身，不是副本；没有存入过该类型时返回 null，访问字段前请先判空。</returns>
        /// <remarks>修改字段不需要再调用 Set；要换成另一个新对象时，才调用 Set。</remarks>
        public static T Get<T>() where T : class
        {
            AppData owner = RequireInstance();
            int index = owner.Index(typeof(T));
            return index < 0 ? null : (T)owner.data[index];
        }

        /// <summary>尝试取得已有实例，类型不存在时返回 false 并输出 null。容器必须已初始化。</summary>
        public static bool TryGet<T>(out T value) where T : class
        {
            value = Get<T>();
            return value != null;
        }

        /// <summary>已有数据时返回原对象，否则创建并登记具有公开无参构造函数的类型。</summary>
        public static T GetOrCreate<T>() where T : class, new()
        {
            if (TryGet(out T value)) return value;
            Writable();
            value = new T();
            Set(value);
            return value;
        }

        /// <summary>移除指定类型，有实际移除时返回 true。不会销毁外部持有的对象。</summary>
        public static bool Remove<T>() where T : class
        {
            AppData owner = Writable();
            int index = owner.Index(typeof(T));
            if (index < 0) return false;
            owner.data.RemoveAt(index);
            owner.indices.Clear();
            return true;
        }

        /// <summary>移除所有类型。若需保留类型并恢复默认值，请使用 ResetAll。</summary>
        public static void Clear()
        {
            AppData owner = Writable();
            owner.data.Clear();
            owner.indices.Clear();
        }

        /// <summary>把一类已有数据换成 new T() 创建的新对象；没有这类数据时直接跳过。</summary>
        /// <typeparam name="T">要重置的具体数据类，必须能通过公开的无参构造函数创建对象。</typeparam>
        /// <remarks>初始值由数据类的字段初始值和无参构造函数决定，不是读取之前的存档。重置后请重新 Get，之前取出的对象仍是旧对象。不会保存或删除文件。</remarks>
        public static void Reset<T>() where T : class, new()
        {
            if (Writable().Index(typeof(T)) >= 0)
                Set(new T());
        }

        /// <summary>重置已经存入的全部数据，每个类型重新创建一份对象，保留原有的类型。</summary>
        /// <remarks>每个数据类都需要公开的无参构造函数，初始值由字段初始值和构造函数决定。全部创建成功后才替换；如果其中一个创建失败，会抛出异常，原数据保持不变。重置后请重新 Get；不会保存或删除文件，也不会还原 Inspector 中之前手动填写的值。</remarks>
        public static void ResetAll()
        {
            AppData owner = Writable();
            owner.updating = true;
            try
            {
                var reset = new List<object>(owner.data.Count);
                foreach (object value in owner.data)
                {
                    if (value == null)
                        throw new InvalidOperationException("数据列表存在空项，请先移除或重新注入。");
                    reset.Add(Activator.CreateInstance(value.GetType()));
                }
                owner.data = reset;
            }
            finally { owner.updating = false; }
        }

        /// <summary>把已经存入的全部数据转成 JSON 字符串，供外部保存或发送。</summary>
        /// <returns>包含数据类型信息和可序列化字段的 JSON；遇到不支持的类型、循环引用等情况时会抛出异常。</returns>
        /// <remarks>在当前帧完成，只检查并导出，不做还原和比较。不写入文件或浏览器；大量数据建议使用 ToJsonAsync。返回的 JSON 可以交给 FromJson 还原。</remarks>
        public static string ToJson()
        {
            return AppDataSnapshot.Serialize(Writable().data);
        }

        /// <summary>仅导出指定的已存类型。保持格式版本 1，未存入时抛出异常。</summary>
        public static string ToJson<T>() where T : class
        {
            Writable();
            return AppDataSnapshot.Serialize(new List<object> { RequiredValue<T>() });
        }

        private static T RequiredValue<T>() where T : class
        {
            return Get<T>() ?? throw new InvalidOperationException("请先存入 " + typeof(T).FullName);
        }

        /// <summary>按类型合并已知数据，缺少的类型保留原对象。全部成功后才提交。</summary>
        public static void FromJson(string json)
        {
            AppData owner = Writable();
            owner.updating = true;
            try { owner.data = AppDataSnapshot.Deserialize(json, owner.data); }
            finally { owner.updating = false; }
        }

        /// <summary>仅接受恰好包含 T 的单类型快照。必须已存入 T，其他类型保持不变。</summary>
        public static void FromJson<T>(string json) where T : class
        {
            AppData owner = Writable();
            var current = new List<object> { RequiredValue<T>() };
            owner.updating = true;
            try
            {
                List<object> restored = AppDataSnapshot.Deserialize(json, current, true);
                owner.data[owner.Index(typeof(T))] = restored[0];
            }
            finally { owner.updating = false; }
        }

        /// <summary>分帧导出，默认每批最多 2048 步、约 1.5 ms。期间不得直接修改已取得的对象。</summary>
        public static AppDataJsonOperation ToJsonAsync(int frameInterval = 1, int chunkSize = DefaultBatch)
            => ToJsonAsync(frameInterval, chunkSize, DefaultBudget);

        /// <summary>指定批次间隔帧数、最多工作步数和单批毫秒预算。预算只在步骤之间检查。</summary>
        public static AppDataJsonOperation ToJsonAsync(int frameInterval, int chunkSize, float budgetMs)
        {
            return ToJsonAsync(false, frameInterval, chunkSize, budgetMs);
        }

        /// <summary>可选择在调用时同步复制可导出字段，再分帧写入 JSON。复制会消耗额外内存和当前帧时间。</summary>
        /// <param name="captureSnapshot">为 true 时，调用返回后直接修改原对象不会影响此次导出。</param>
        /// <param name="frameInterval">两批之间的间隔帧数，至少为 1。</param>
        /// <param name="chunkSize">每批最多执行的步骤数，至少为 1。</param>
        /// <param name="budgetMs">每批的软时间预算，单位毫秒，不含同步复制。</param>
        public static AppDataJsonOperation ToJsonAsync(bool captureSnapshot, int frameInterval = 1,
            int chunkSize = DefaultBatch, float budgetMs = DefaultBudget)
        {
            AppData owner = RequireJsonOwner(frameInterval, chunkSize, budgetMs);
            var writer = new AppDataJsonWriter();
            var operation = new AppDataJsonOperation();
            List<object> values = owner.data;
            if (captureSnapshot)
            {
                owner.updating = true;
                try { values = AppDataSnapshot.Capture(values); }
                catch (Exception error)
                {
                    operation.Complete(null, error);
                    return operation;
                }
                finally { owner.updating = false; }
            }
            return owner.StartJson(operation, writer.Write(values, operation),
                () => writer.Output.ToString(), frameInterval, chunkSize, budgetMs);
        }

        /// <summary>分帧还原已知类型。成功前保留原对象，失败或取消时不提交。期间不要直接修改字段。</summary>
        public static AppDataJsonOperation FromJsonAsync(string json, int frameInterval = 1, int chunkSize = DefaultBatch)
            => FromJsonAsync(json, frameInterval, chunkSize, DefaultBudget);

        /// <summary>指定批次间隔帧数、最多工作步数和单批毫秒预算。导入操作的 Json 始终为 null。</summary>
        public static AppDataJsonOperation FromJsonAsync(string json, int frameInterval, int chunkSize, float budgetMs)
        {
            AppData owner = RequireJsonOwner(frameInterval, chunkSize, budgetMs);
            var reader = new AppDataJsonReader();
            var operation = new AppDataJsonOperation();
            return owner.StartJson(operation, reader.Read(json, owner.data, operation),
                () => { owner.data = reader.Result; return null; }, frameInterval, chunkSize, budgetMs);
        }

        private static AppData RequireJsonOwner(int frameInterval, int chunkSize, float budgetMs)
        {
            if (frameInterval < 1) throw new ArgumentOutOfRangeException(nameof(frameInterval));
            if (chunkSize < 1) throw new ArgumentOutOfRangeException(nameof(chunkSize));
            if (!(budgetMs > 0) || float.IsInfinity(budgetMs)) throw new ArgumentOutOfRangeException(nameof(budgetMs));
            AppData owner = Writable();
            if (!owner.isActiveAndEnabled)
                throw new InvalidOperationException("分帧 JSON 转换需要处于活动状态的 AppData。");
            return owner;
        }

        private AppDataJsonOperation StartJson(AppDataJsonOperation operation, IEnumerable<int> work,
            Func<string> finish, int interval, int batch, float budgetMs)
        {
            active = operation;
            StartCoroutine(RunJson(operation, work, finish, interval, batch, budgetMs));
            return operation;
        }

        private IEnumerator RunJson(AppDataJsonOperation operation, IEnumerable<int> work,
            Func<string> finish, int interval, int batch, float budgetMs)
        {
            var clock = new System.Diagnostics.Stopwatch();
            double ticks = budgetMs * System.Diagnostics.Stopwatch.Frequency / 1000.0;
            yield return null;
            using (var steps = work.GetEnumerator())
            {
                while (!operation.IsDone)
                {
                    clock.Restart();
                    try
                    {
                        for (int i = 0; i < batch && !operation.IsDone; i++)
                        {
                            if (!steps.MoveNext())
                            {
                                // 构造函数等用户代码可能在 MoveNext 内取消操作或停用组件。
                                if (!operation.IsDone) operation.Complete(finish(), null);
                                break;
                            }
                            if (clock.ElapsedTicks >= ticks) break;
                        }
                    }
                    catch (Exception error) { operation.Complete(null, error); }
                    for (int frame = 0; frame < interval && !operation.IsDone; frame++)
                        yield return null;
                }
            }
            if (active == operation) active = null;
        }

        /// <summary>取得已初始化的 AppData；如果还没有，就抛出异常提示先创建并初始化组件。</summary>
        /// <returns>当前正在使用的 AppData 组件。</returns>
        private static AppData RequireInstance()
        {
            if (instance == null)
                throw new InvalidOperationException("请先在启动场景的专用根对象上挂载唯一 AppData，并等待 Awake 完成。");
            return instance;
        }

        private void OnDisable()
        {
            active?.Cancel();
            active = null;
        }

        /// <summary>当前使用的组件被销毁时清除记录；销毁重复组件不会影响正在使用的组件。</summary>
        private void OnDestroy()
        {
            if (ReferenceEquals(instance, this))
                instance = null;
        }
    }
}
