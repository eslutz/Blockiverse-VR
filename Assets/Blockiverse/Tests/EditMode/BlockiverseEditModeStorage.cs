using Blockiverse.Core;
using NUnit.Framework;
using UnityEngine;

namespace Blockiverse.Tests.EditMode
{
    public sealed class BlockiverseEditModeStorage
    {
        [Test]
        public void EditorTestsLeaveNativePlayerPreferencesAndPlayerDirectoriesAlone()
        {
            Assert.That(BlockiversePlayerStorage.Root, Is.Not.EqualTo(Application.persistentDataPath));
            string key = "Blockiverse.Test." + System.Guid.NewGuid().ToString("N");
            try
            {
                BlockiversePlayerStorage.SetInt(key, 31);
                BlockiversePlayerStorage.Save();
                Assert.That(PlayerPrefs.HasKey(key), Is.False);
                Assert.That(BlockiversePlayerStorage.GetInt(key), Is.EqualTo(31));
            }
            finally
            {
                BlockiversePlayerStorage.DeleteKey(key);
            }
        }
    }
}
