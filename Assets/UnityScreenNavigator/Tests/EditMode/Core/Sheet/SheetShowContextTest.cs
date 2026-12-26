using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;
using RuntimeSheet = UnityScreenNavigator.Sheet;

namespace UnityScreenNavigator.Tests.EditMode.Core.Sheet
{
    public abstract class SheetShowContextTest
    {
        private readonly List<GameObject> _gameObjects = new();

        [TearDown]
        public void TearDown()
        {
            foreach (var gameObject in _gameObjects)
                Object.DestroyImmediate(gameObject);

            _gameObjects.Clear();
        }

        public sealed class Create : SheetShowContextTest
        {
            [Test]
            public void 表示中のシートがない_進入シートだけを設定する()
            {
                var enterSheet = CreateSheet("enter");
                var sheets = new Dictionary<string, RuntimeSheet> { { "enter", enterSheet } };

                var context = SheetShowContext.Create("enter", null, sheets);

                Assert.That(context.SheetId, Is.EqualTo("enter"));
                Assert.That(context.EnterSheet, Is.SameAs(enterSheet));
                Assert.That(context.ExitSheetId, Is.Null);
                Assert.That(context.ExitSheet, Is.Null);
            }

            [Test]
            public void 表示中のシートがある_そのシートを退出対象にする()
            {
                var currentSheet = CreateSheet("current");
                var enterSheet = CreateSheet("enter");
                var sheets = new Dictionary<string, RuntimeSheet>
                {
                    { "current", currentSheet },
                    { "enter", enterSheet }
                };

                var context = SheetShowContext.Create("enter", "current", sheets);

                Assert.That(context.EnterSheet, Is.SameAs(enterSheet));
                Assert.That(context.ExitSheetId, Is.EqualTo("current"));
                Assert.That(context.ExitSheet, Is.SameAs(currentSheet));
            }

            [Test]
            public void 未登録のIDを指定する_シートが見つからない例外を投げる()
            {
                var sheets = new Dictionary<string, RuntimeSheet>();

                var exception = Assert.Throws<ArgumentException>(
                    () => SheetShowContext.Create("missing", null, sheets));

                Assert.That(exception.ParamName, Is.EqualTo("sheetId"));
                Assert.That(exception.Message, Does.StartWith("The sheet with id 'missing' is not found."));
            }
        }

        private RuntimeSheet CreateSheet(string name)
        {
            var gameObject = new GameObject(name);
            _gameObjects.Add(gameObject);
            return gameObject.AddComponent<RuntimeSheet>();
        }
    }
}
