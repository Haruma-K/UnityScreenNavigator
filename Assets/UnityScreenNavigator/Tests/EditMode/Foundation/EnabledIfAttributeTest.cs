using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEditor;

namespace UnityScreenNavigator.Tests.EditMode.Foundation
{
    public sealed class EnabledIfAttributeTest
    {
        [Test]
        public void プレイヤー向けにコンパイルする_UnityEditorのusingが除外される()
        {
            var scriptPath = AssetDatabase.GUIDToAssetPath("19b606684c9311f4288df9550105af3d");
            var script = AssetDatabase.LoadAssetAtPath<MonoScript>(scriptPath);

            Assert.That(script, Is.Not.Null);
            var playerSource = Regex.Replace(script.text,
                @"(?ms)^[ \t]*#if[ \t]+UNITY_EDITOR[ \t]*\r?\n.*?^[ \t]*#endif\b[^\r\n]*", string.Empty);
            Assert.That(playerSource, Does.Not.Match(@"\busing\s+UnityEditor\s*;"));
        }
    }
}
