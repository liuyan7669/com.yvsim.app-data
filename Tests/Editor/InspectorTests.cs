using System;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Yvsim.AppData.Editor;
using Object = UnityEngine.Object;

namespace Yvsim.AppData.Tests
{
    public sealed class InspectorTests
    {
        [Serializable]
        public class Entry
        {
            [Tooltip("用于验证撤销后的字段值。")]
            public int value = 10;
        }

        [Test]
        public void AddOnlyOnceAndUndoRemovePreservesFields()
        {
            var root = new GameObject("AppData Inspector Test");
            var data = root.AddComponent<AppData>();
            var editor = UnityEditor.Editor.CreateEditor(data);
            try
            {
                Assert.IsFalse(AppDataHierarchyCreator.CanCreate());
                Assert.IsInstanceOf<AppDataEditor>(editor);
                var flags = BindingFlags.Instance | BindingFlags.NonPublic;
                var add = editor.GetType().GetMethod("AddData", flags);
                var remove = editor.GetType().GetMethod("RemoveData", flags);
                SerializedProperty Entries()
                {
                    editor.serializedObject.Update();
                    return editor.serializedObject.FindProperty("data");
                }

                add.Invoke(editor, new object[] { typeof(Entry) });
                add.Invoke(editor, new object[] { typeof(Entry) });
                Assert.AreEqual(1, Entries().arraySize);
                Entries().GetArrayElementAtIndex(0).FindPropertyRelative("value").intValue = 25;
                editor.serializedObject.ApplyModifiedProperties();
                Undo.IncrementCurrentGroup();
                remove.Invoke(editor, new object[] { 0 });
                Assert.AreEqual(0, Entries().arraySize);
                Undo.FlushUndoRecordObjects();
                Undo.PerformUndo();
                Assert.AreEqual(25, Entries().GetArrayElementAtIndex(0).FindPropertyRelative("value").intValue);
            }
            finally
            {
                Object.DestroyImmediate(editor);
                Object.DestroyImmediate(root);
            }
        }
    }
}
