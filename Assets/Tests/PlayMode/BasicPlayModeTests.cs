using NUnit.Framework;
using System.Collections;
using UnityEngine;
using UnityEngine.TestTools;

namespace PlayModeTests
{
    // This test assembly is intended to be run by Unity's PlayMode Test Runner only.
    // It is excluded from MSBuild by residing under a dedicated asmdef with UNITY_INCLUDE_TESTS.
    public class BasicPlayModeTests
    {
        [UnityTest]
        public IEnumerator SceneStarts_WithActiveGameObject()
        {
            var go = new GameObject("PlayModeTemp");
            try
            {
                yield return null; // wait one frame in PlayMode
                Assert.IsNotNull(GameObject.Find("PlayModeTemp"));
            }
            finally
            {
                Object.Destroy(go);
            }
        }
    }
}
