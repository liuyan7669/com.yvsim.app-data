using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Yvsim.AppData.Tests
{
    public sealed class AppDataTests
    {
        [Serializable]
        public class Row
        {
            public int score = 12;
            public string title;
            public List<string> tags = new List<string>();
            public int[] numbers;
            public List<Other> children;
            public List<Info> structs;
            [SerializeField] private int hidden = 23;
            public int Hidden { get => hidden; set => hidden = value; }
            [NonSerialized] public int temporary;
        }

        [Serializable] public struct Info { public string name; public bool enabled; }
        [Serializable] public class Other { public int points = 9; }
        [Serializable] public class Derived : Other { public new int points; }
        [Serializable] public class Chain { public Chain next; }
        [Serializable] public class Map { public Dictionary<string, int> map; }
        [Serializable] public class Table { public Hashtable table = new Hashtable(); }
        [Serializable] public class BadArray { public int[,] matrix; }
        [Serializable] public class Nested { public List<int[]> items; }
        [Serializable] public class UnityReference { public GameObject target; }
        [Serializable] public class Managed { [SerializeReference] public Other item; }
        [Serializable] public class NeedsArg
        {
            public int value;
            public NeedsArg(int number) { value = number; }
        }
        public enum State : ulong { Large = ulong.MaxValue }
        [Serializable]
        public class Numbers
        {
            public State state;
            public char symbol;
            public float amount;
            public double precise;
            public long min;
            public ulong max;
        }

        private AppData owner;

        [SetUp]
        public void Setup()
        {
            Assert.False(AppData.IsInitialized);
            owner = new GameObject("AppData Test").AddComponent<AppData>();
        }

        [TearDown]
        public void End()
        {
            Time.timeScale = 1;
            if (owner) Object.DestroyImmediate(owner.gameObject);
        }

        [Test]
        public void AccessAndRemovePreserveOtherTypes()
        {
            Assert.IsFalse(AppData.TryGet<Row>(out var missing));
            Assert.IsNull(missing);
            AppData.Reset<Row>();
            Assert.AreEqual(0, AppData.Count);
            var a = AppData.GetOrCreate<Row>();
            a.score = 78;
            Assert.AreSame(a, AppData.GetOrCreate<Row>());
            var other = AppData.GetOrCreate<Other>();
            Assert.AreEqual(2, AppData.Count);
            AppData.Reset<Row>();
            Assert.AreEqual(12, AppData.Get<Row>().score);
            Assert.AreNotSame(a, AppData.Get<Row>());
            Assert.True(AppData.Remove<Row>());
            Assert.False(AppData.Remove<Row>());
            Assert.AreSame(other, AppData.Get<Other>());
            AppData.Set(a);
            Assert.AreSame(a, AppData.Get<Row>());
            AppData.ResetAll();
            Assert.AreEqual(2, AppData.Count);
            Assert.AreNotSame(other, AppData.Get<Other>());
            AppData.Clear();
            Assert.AreEqual(0, AppData.Count);
            Assert.False(AppData.Contains<Row>());
            Assert.IsNull(AppData.Get<Other>());
            AppData.FromJson(AppData.ToJson());
        }

        [Test]
        public void InvalidRootsAreRejectedBeforeInsertion()
        {
            Assert.Throws<ArgumentNullException>(() => AppData.Set<Row>(null));
            Assert.Throws<ArgumentException>(() => AppData.Set(new object()));
            Assert.Throws<ArgumentException>(() => AppData.Set("text"));
            Assert.Throws<ArgumentException>(() => AppData.Set(new List<int>()));
            Assert.Throws<ArgumentException>(() => AppData.Set(new Hashtable()));
            Assert.Throws<ArgumentException>(() => AppData.Set(owner));
            Assert.Throws<ArgumentException>(() => AppData.Set<Other>(new Derived()));
            Assert.AreEqual(0, AppData.Count);
        }

        [Test]
        public void SingleTypeUsesTheSameFormatAndRequiresExactlyOneMatchingEntry()
        {
            Assert.Throws<InvalidOperationException>(() => AppData.ToJson<Row>());
            var empty = AppData.ToJson();
            AppData.Set(new Row { score = 77 });
            var json = AppData.ToJson<Row>();
            Assert.AreEqual(AppData.ToJson(), json);
            var other = AppData.GetOrCreate<Other>();
            AppData.Reset<Row>();
            var current = AppData.Get<Row>();
            Assert.Throws<InvalidDataException>(() => AppData.FromJson<Row>(empty));
            Assert.Throws<InvalidDataException>(() => AppData.FromJson<Row>(AppData.ToJson()));
            Assert.Throws<InvalidDataException>(() => AppData.FromJson<Other>(json));
            Assert.AreSame(current, AppData.Get<Row>());
            AppData.FromJson<Row>(json);
            Assert.AreEqual(77, AppData.Get<Row>().score);
            Assert.AreSame(other, AppData.Get<Other>());
            AppData.Reset<Row>();
            AppData.FromJson(json);
            Assert.AreEqual(77, AppData.Get<Row>().score);
            Assert.AreSame(other, AppData.Get<Other>());
            AppData.Clear();
            Assert.Throws<InvalidOperationException>(() => AppData.FromJson<Row>(json));
            Assert.Throws<InvalidDataException>(() => AppData.FromJson(json));
        }

        private static Row MakeRow()
        {
            return new Row
            {
                title = new string('a', 127) + "测试\n🚘\\\"/\t\b\r\f\0" + new string('b', 1300),
                tags = new List<string> { "x", null, "" },
                numbers = new[] { 0, -3, int.MaxValue },
                children = new List<Other> { null, new Other { points = 11 } },
                structs = new List<Info> { new Info { name = null, enabled = true } },
                score = -20, Hidden = 99, temporary = 67
            };
        }

        private static void Compare(Row expected)
        {
            var actual = AppData.Get<Row>();
            Assert.AreNotSame(expected, actual);
            Assert.AreEqual(99, actual.Hidden);
            Assert.AreEqual(-20, actual.score);
            Assert.AreEqual(expected.title, actual.title);
            CollectionAssert.AreEqual(expected.tags, actual.tags);
            CollectionAssert.AreEqual(expected.numbers, actual.numbers);
            Assert.Null(actual.children[0]);
            Assert.AreEqual(11, actual.children[1].points);
            Assert.Null(actual.structs[0].name);
            Assert.IsTrue(actual.structs[0].enabled);
            Assert.AreEqual(0, actual.temporary);
        }

        [Test]
        public void RoundTrip()
        {
            var row = MakeRow();
            AppData.Set(row);
            var json = AppData.ToJson();
            AppData.Reset<Row>();
            AppData.FromJson(json);
            Compare(row);
        }

        [Test]
        public void NumberBoundariesAndSpecialValues()
        {
            AppData.Set(new Numbers
            {
                state = State.Large, symbol = '界', amount = float.MaxValue,
                precise = double.MaxValue, min = long.MinValue, max = ulong.MaxValue
            });
            AppData.FromJson(AppData.ToJson());
            var n = AppData.Get<Numbers>();
            Assert.AreEqual(State.Large, n.state);
            Assert.AreEqual('界', n.symbol);
            Assert.AreEqual(float.MaxValue, n.amount);
            Assert.AreEqual(double.MaxValue, n.precise);
            Assert.AreEqual(long.MinValue, n.min);
            Assert.AreEqual(ulong.MaxValue, n.max);
            n.amount = float.NaN;
            Assert.Throws<NotSupportedException>(() => AppData.ToJson());
            n.amount = 0;
            n.precise = double.PositiveInfinity;
            Assert.Throws<NotSupportedException>(() => AppData.ToJson());
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase("{\"formatVersion\":1,\"formatVersion\":1,\"entries\":[]}")]
        [TestCase("{\"formatVersion\":2,\"entries\":[]}")]
        [TestCase("{\"formatVersion\":1,\"entries\":[]}x")]
        [TestCase("{\"formatVersion\":1,\"entries\":[null]}")]
        public void BadDocumentPreservesOriginal(string json)
        {
            var current = AppData.GetOrCreate<Row>();
            Assert.Throws<InvalidDataException>(() => AppData.FromJson(json));
            Assert.AreSame(current, AppData.Get<Row>());
        }

        [TestCase("99999999999999")]
        [TestCase("true")]
        [TestCase("null")]
        [TestCase("[]")]
        [TestCase("{}")]
        [TestCase("01")]
        [TestCase("1e")]
        public void BadSecondEntryIsAtomic(string invalid)
        {
            AppData.Set(new Row { score = 55 });
            var other = AppData.GetOrCreate<Other>();
            string json = AppData.ToJson().Replace("points\\\":9", "points\\\":" + invalid);
            var first = new Row { score = 88 };
            AppData.Set(first);
            Assert.Throws<InvalidDataException>(() => AppData.FromJson(json));
            Assert.AreSame(first, AppData.Get<Row>());
            Assert.AreSame(other, AppData.Get<Other>());
        }

        [Test]
        public void ResetAllIsAtomicWithoutDefaultConstructor()
        {
            var first = AppData.GetOrCreate<Row>();
            AppData.Set(new NeedsArg(17));
            Assert.Catch(() => AppData.ResetAll());
            Assert.AreSame(first, AppData.Get<Row>());
            AppData.FromJson(AppData.ToJson());
            Assert.AreEqual(17, AppData.Get<NeedsArg>().value);
        }

        [Test]
        public void RejectLossyTypesBeforeExport()
        {
            Reject(new Table { table = { ["score"] = 123 } });
            Reject(new Map());
            Reject(new Derived());
            Reject(new BadArray());
            Reject(new Nested());
            Reject(new UnityReference());
            Reject(new Managed());
            Reject(new Row { children = new List<Other> { new Derived() } });
        }

        private static void Reject<T>(T value) where T : class
        {
            AppData.Set(value);
            Assert.Throws<NotSupportedException>(() => AppData.ToJson());
            AppData.Clear();
        }

        [Test]
        public void RejectCyclesAndExcessiveDepthBeforeExport()
        {
            var root = new Chain();
            root.next = root;
            Reject(root);
            var node = root;
            for (int i = 0; i < 130; i++) node = node.next = new Chain();
            Reject(root);
        }

        [UnityTest]
        public IEnumerator AsyncRoundTripWithTimePaused()
        {
            Time.timeScale = 0;
            var row = MakeRow();
            AppData.Set(row);
            string expected = AppData.ToJson();
            int start = Time.frameCount;
            var export = AppData.ToJsonAsync(2, 4);
            Assert.False(export.IsDone);
            yield return export;
            Assert.IsNull(export.Error);
            Assert.AreEqual(expected, export.Json);
            Assert.Greater(Time.frameCount - start, 2);
            AppData.Reset<Row>();
            var current = AppData.Get<Row>();
            var read = AppData.FromJsonAsync(expected, 1, 4);
            float last = 0;
            while (!read.IsDone)
            {
                Assert.AreSame(current, AppData.Get<Row>());
                Assert.GreaterOrEqual(read.Progress, last);
                last = read.Progress;
                yield return null;
            }
            Assert.IsNull(read.Error);
            Compare(row);
            Assert.IsNull(read.Json);
            var bad = AppData.FromJsonAsync("broken");
            yield return bad;
            Assert.IsInstanceOf<InvalidDataException>(bad.Error);
            Assert.False(AppData.IsBusy);
            Compare(row);
        }

        [UnityTest]
        public IEnumerator RejectConflictsAndKeepOriginalUntilCommit()
        {
            AppData.Set(MakeRow());
            var json = AppData.ToJson();
            AppData.Reset<Row>();
            var old = AppData.Get<Row>();
            var op = AppData.FromJsonAsync(json, 1, 8);
            yield return null;
            Assert.True(AppData.IsBusy);
            Assert.AreSame(old, AppData.GetOrCreate<Row>());
            Assert.Throws<InvalidOperationException>(() => AppData.GetOrCreate<Other>());
            Assert.Throws<InvalidOperationException>(() => AppData.Set(new Other()));
            Assert.Throws<InvalidOperationException>(() => AppData.Reset<Row>());
            Assert.Throws<InvalidOperationException>(() => AppData.ResetAll());
            Assert.Throws<InvalidOperationException>(() => AppData.Remove<Row>());
            Assert.Throws<InvalidOperationException>(() => AppData.Clear());
            Assert.Throws<InvalidOperationException>(() => AppData.ToJson());
            Assert.Throws<InvalidOperationException>(() => AppData.FromJson(json));
            Assert.Throws<InvalidOperationException>(() => AppData.ToJsonAsync());
            Assert.Throws<InvalidOperationException>(() => AppData.FromJsonAsync(json));
            yield return op;
            Assert.Null(op.Error);
            Assert.False(AppData.IsBusy);
            Assert.AreEqual(-20, AppData.Get<Row>().score);
        }

        [UnityTest]
        public IEnumerator UserCancelAllowsImmediateRestart()
        {
            AppData.Set(MakeRow());
            var json = AppData.ToJson();
            AppData.Reset<Row>();
            var current = AppData.Get<Row>();
            var op = AppData.FromJsonAsync(json, 1, 1);
            for (int i = 0; i < 500 && op.Progress < 0.99f; i++) yield return null;
            Assert.False(op.IsDone);
            op.Cancel();
            op.Cancel();
            Assert.True(op.IsDone);
            Assert.AreEqual(1f, op.Progress);
            Assert.IsInstanceOf<OperationCanceledException>(op.Error);
            Assert.False(AppData.IsBusy);
            var next = AppData.ToJsonAsync();
            yield return next;
            next.Cancel();
            Assert.Null(next.Error);
            Assert.AreSame(current, AppData.Get<Row>());
            Assert.AreEqual(AppData.ToJson(), next.Json);
        }

        [UnityTest]
        public IEnumerator DisableAndDestroyCancel()
        {
            var row = AppData.GetOrCreate<Row>();
            var op = AppData.FromJsonAsync(AppData.ToJson(), 1, 1);
            yield return null;
            owner.enabled = false;
            Assert.IsInstanceOf<OperationCanceledException>(op.Error);
            Assert.Throws<InvalidOperationException>(() => AppData.ToJsonAsync());
            Assert.AreSame(row, AppData.Get<Row>());
            owner.enabled = true;
            var export = AppData.ToJsonAsync();
            Object.DestroyImmediate(owner.gameObject);
            Assert.IsInstanceOf<OperationCanceledException>(export.Error);
            Assert.False(AppData.IsInitialized);
            Assert.False(AppData.IsBusy);
            Assert.Throws<InvalidOperationException>(() => AppData.Get<Row>());
        }

        [Test]
        public void RejectInvalidScheduling()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => AppData.ToJsonAsync(0));
            Assert.Throws<ArgumentOutOfRangeException>(() => AppData.FromJsonAsync("", 1, 0));
            Assert.Throws<ArgumentOutOfRangeException>(() => AppData.ToJsonAsync(1, 2, float.NaN));
            Assert.Throws<ArgumentOutOfRangeException>(() => AppData.FromJsonAsync("", 1, 2, -1));
            Assert.Throws<ArgumentOutOfRangeException>(() => AppData.ToJsonAsync(1, 2, float.PositiveInfinity));
            Assert.False(AppData.IsBusy);
        }

        [UnityTest]
        public IEnumerator AsyncFailureNeverReturnsPartialJson()
        {
            AppData.Set(new Derived());
            var export = AppData.ToJsonAsync();
            yield return export;
            Assert.IsInstanceOf<NotSupportedException>(export.Error);
            Assert.Null(export.Json);
            Assert.False(AppData.IsBusy);
        }

        [UnityTest]
        public IEnumerator LargeSingleTypeReportsProgress()
        {
            var row = new Row { numbers = Enumerable.Range(0, 10000).ToArray() };
            AppData.Set(row);
            int start = Time.frameCount;
            var export = AppData.ToJsonAsync();
            bool intermediate = false;
            float last = 0;
            while (!export.IsDone)
            {
                Assert.GreaterOrEqual(export.Progress, last);
                last = export.Progress;
                if (last > 0 && last < 1) intermediate = true;
                yield return null;
            }
            int writeFrames = Time.frameCount - start;
            Assert.True(intermediate);
            Assert.Null(export.Error);
            AppData.Reset<Row>();
            start = Time.frameCount;
            var import = AppData.FromJsonAsync(export.Json);
            yield return import;
            Assert.Null(import.Error);
            CollectionAssert.AreEqual(row.numbers, AppData.Get<Row>().numbers);
            Debug.Log($"10000 integers: {export.Json.Length} chars, write {writeFrames} frames, read {Time.frameCount - start} frames");
        }

        [UnityTest]
        public IEnumerator SnapshotNeverMixesLaterWrites()
        {
            var row = MakeRow();
            AppData.Set(row);
            var before = AppData.ToJson();
            var export = AppData.ToJsonAsync(captureSnapshot: true, chunkSize: 2);
            row.numbers[0] = 200;
            row.title = "changed";
            yield return null;
            row.tags.Clear();
            row.children[1].points = 88;
            row.structs.Clear();
            yield return export;
            Assert.Null(export.Error);
            Assert.AreEqual(before, export.Json);
            Assert.AreEqual(88, row.children[1].points);
            AppData.Set(new Table());
            var bad = AppData.ToJsonAsync(captureSnapshot: true);
            Assert.IsInstanceOf<NotSupportedException>(bad.Error);
            Assert.False(AppData.IsBusy);
        }

        [UnityTest]
        public IEnumerator DuplicateAndSceneChange()
        {
            var original = AppData.GetOrCreate<Row>();
            var duplicate = new GameObject("duplicate").AddComponent<AppData>();
            yield return null;
            Assert.True(duplicate == null);
            var scene = SceneManager.CreateScene("AppData additional scene");
            SceneManager.SetActiveScene(scene);
            yield return null;
            Assert.AreSame(original, AppData.Get<Row>());
            yield return SceneManager.UnloadSceneAsync(scene);
            Assert.AreSame(original, AppData.Get<Row>());
        }
    }
}
