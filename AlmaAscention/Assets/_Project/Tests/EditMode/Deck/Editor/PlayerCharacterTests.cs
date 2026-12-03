using System.Linq;
using CNF.AbilitySystem;
using CNF.Data;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public sealed class PlayerCharacterTests
{
    private const string PrefabPath = "Assets/PlayerCharacter/PlayerCharacter.prefab";

    [Test]
    public void SharedPrefab_HasMovementAnimationAndCombatState()
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        var player = prefab.GetComponent<PlayerCharacter>();
        Assert.That(player, Is.Not.Null);
        Assert.That(player.Status, Is.SameAs(prefab.GetComponent<StatusController>()));
        Assert.That(prefab.GetComponent<PlayerCharacterController>().enabled, Is.True);
        Assert.That(prefab.GetComponent<PlayerCharacterAnimation>(), Is.Not.Null);
        Assert.That(player.Portrait, Is.Not.Null);
        Assert.That(prefab.GetComponentInChildren<SpriteRenderer>().enabled, Is.True);
    }

    [Test]
    public void PrepareForBattle_UsesRunStatsAndClearsPreviousCombatState()
    {
        var instance = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath));
        try
        {
            var player = instance.GetComponent<PlayerCharacter>();
            var portrait = player.Portrait;
            player.Status.AddStatus(StatusKeys.Poison, 4);
            player.Status.AddBlock(10);
            player.Status.TakeDirectDamage(80);

            player.PrepareForBattle(37, 92);

            Assert.That(player.Status.TeamID, Is.Zero);
            Assert.That(player.Status.CurrentHP, Is.EqualTo(37));
            Assert.That(player.Status.MaxHP, Is.EqualTo(92));
            Assert.That(player.Status.CurrentMana, Is.EqualTo(3));
            Assert.That(player.Status.Block, Is.Zero);
            Assert.That(player.Status.GetStatus(StatusKeys.Poison), Is.Zero);
            Assert.That(player.Status.IsAlive, Is.True);
            Assert.That(instance.GetComponent<PlayerCharacterController>().enabled, Is.False);
            Assert.That(instance.GetComponentInChildren<SpriteRenderer>().enabled, Is.False);
            Assert.That(player.Portrait, Is.SameAs(portrait));
        }
        finally { Object.DestroyImmediate(instance); }
    }

    [Test]
    public void TerminalAndBattle_ReferenceTheSamePlayerPrefab()
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        var terminal = EditorSceneManager.OpenPreviewScene("Assets/Scenes/TerminalScene.unity");
        try
        {
            var player = terminal.GetRootGameObjects()
                .SelectMany(root => root.GetComponentsInChildren<PlayerCharacter>(true)).Single();
            Assert.That(PrefabUtility.GetCorrespondingObjectFromSource(player.gameObject), Is.EqualTo(prefab));
        }
        finally { EditorSceneManager.ClosePreviewScene(terminal); }

        var battle = EditorSceneManager.OpenPreviewScene("Assets/Scenes/BattleScene.unity");
        try
        {
            var controller = battle.GetRootGameObjects()
                .SelectMany(root => root.GetComponentsInChildren<BattleScene>(true)).Single();
            var serialized = new SerializedObject(controller);
            Assert.That(serialized.FindProperty("playerPrefab").objectReferenceValue,
                Is.EqualTo(prefab.GetComponent<PlayerCharacter>()));
            var portrait = serialized.FindProperty("playerPortrait").objectReferenceValue as UnityEngine.UI.Image;
            Assert.That(portrait, Is.Not.Null);
            Assert.That(portrait.name, Is.EqualTo("PlayerPortrait"));
        }
        finally { EditorSceneManager.ClosePreviewScene(battle); }
    }
}
