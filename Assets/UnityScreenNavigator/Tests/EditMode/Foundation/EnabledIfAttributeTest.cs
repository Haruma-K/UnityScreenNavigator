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
            Assert.That(script.text, Does.Match(
                @"(?m)^[ \t]*#if[ \t]+UNITY_EDITOR\s+using[ \t]+UnityEditor;\s+#endif\b"));
        }
    }
}
