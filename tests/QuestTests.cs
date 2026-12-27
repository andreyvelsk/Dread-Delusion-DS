using System.Text.Json;
using DreadDelusionCompanion.Domain;
using DreadDelusionCompanion.GameAdapter;
using DreadDelusionCompanion.Protocol;
using UnityEngine;
using GameTask = global::Task;

static class QuestTests
{
    private static void Check(bool value, string message) { if (!value) throw new Exception(message); }

    public static void Main()
    {
        ProviderFiltersAndPreservesOrder();
        ProviderUnavailableCases();
        ProviderExceptionSafety();
        IconCacheSharesBySpriteRefAndInvalidatesByContextAndClear();
        MissingIconIsRetriedWhenDatabaseOrSpriteAppears();
        Comparer();
        Serializer();
        Console.WriteLine("PASS: quest provider filtering/order/availability, icon cache, comparer and serializer");
    }

    private static void ProviderFiltersAndPreservesOrder()
    {
        ResetStubs();
        var db = new DelusionItemDatabase();
        db.SetSprite("QUEST_ICON", MakeSprite("QuestIcon", 8, 8, 42));
        DelusionItemDatabase.instance = db;

        var current = new TaskStage { stageID = "stage-1", stageDescription = "Find the bell tower" };
        DelusionTasks.instance = new DelusionTasks
        {
            playerTasks = new TaskData
            {
                taskDataList = new List<GameTask>
                {
                    new GameTask
                    {
                        taskID = "q3", taskTitle = "Third", taskSpriteID = "QUEST_ICON",
                        activeStage = current, sortNum = 30
                    },
                    new GameTask
                    {
                        taskID = "done", taskTitle = "Completed", taskSpriteID = "QUEST_ICON",
                        isComplete = true, activeStage = current, sortNum = 1
                    },
                    new GameTask
                    {
                        taskID = "q1", taskTitle = "First", taskSpriteID = "MISSING_ICON",
                        activeStage = new TaskStage { stageID = "stage-2", stageDescription = "Second step" },
                        sortNum = 10
                    },
                    new GameTask
                    {
                        taskID = "q2", taskTitle = "Second", taskSpriteID = "QUEST_ICON",
                        isComplete = false, activeStage = null, sortNum = 20
                    },
                    new GameTask
                    {
                        taskID = "q4", taskTitle = "No sprite", taskSpriteID = "",
                        activeStage = null, sortNum = 40
                    },
                    null!
                }
            }
        };

        int readsBefore = Texture2D.Reads;
        var provider = new QuestSnapshotProvider();
        var snapshot = provider.Read(new DelusionStats { Id = 1 });

        Check(snapshot.Available, "active quest list must be available");
        Check(snapshot.Reason == null, "available snapshot must have no reason");
        Check(snapshot.Quests.Count == 4, "active tasks must be kept in game order");
        Check(snapshot.Quests[0].Id == "q3" && snapshot.Quests[1].Id == "q1"
            && snapshot.Quests[2].Id == "q2" && snapshot.Quests[3].Id == "q4",
            "quests must keep the game's taskDataList order (not sortNum)");
        Check(snapshot.Completed != null && snapshot.Completed.Count == 1 && snapshot.Completed[0].Id == "done",
            "completed tasks must be returned in their own list in taskDataList order");
        Check(snapshot.Completed[0].Title == "Completed" && snapshot.Completed[0].Description == "Find the bell tower",
            "completed quest title and description must be read");
        Check(snapshot.Completed[0].Icon == snapshot.Quests[0].Icon, "completed and active quests share the cached icon");
        Check(snapshot.Quests[0].Title == "Third" && snapshot.Quests[1].Title == "First",
            "quest titles must be read");
        Check(snapshot.Quests[0].Description == "Find the bell tower", "active stage description must be read");
        Check(snapshot.Quests[1].Description == "Second step", "second quest stage description must be read");
        Check(snapshot.Quests[2].Description == "", "null activeStage must produce an empty description");
        Check(snapshot.Quests[0].Icon.StartsWith("data:image/png;base64,"), "icon must be a PNG data URL");
        Check(snapshot.Quests[1].Icon == "", "missing sprite must produce an empty icon");
        Check(snapshot.Quests[2].Icon == snapshot.Quests[0].Icon, "shared sprite ref must share the cached icon");
        Check(snapshot.Quests[3].Icon == "", "empty taskSpriteID must produce an empty icon");
        Check(Texture2D.Reads == readsBefore + 1, "one shared sprite must be read from the texture once");

        // Empty active list is available with zero quests.
        DelusionTasks.instance = new DelusionTasks
        {
            playerTasks = new TaskData { taskDataList = new List<GameTask>() }
        };
        var empty = provider.Read(new DelusionStats { Id = 1 });
        Check(empty.Available, "empty active list must still be available");
        Check(empty.Quests.Count == 0, "empty active list must have zero quests");
        Check(empty.Completed != null && empty.Completed.Count == 0, "empty active list must have zero completed quests");
        Check(empty.Reason == null, "empty active list must have no reason");

        // A list containing only completed tasks is available with zero active quests and the
        // completed task in the completed list.
        DelusionTasks.instance = new DelusionTasks
        {
            playerTasks = new TaskData
            {
                taskDataList = new List<GameTask>
                {
                    new GameTask { taskID = "done-only", taskTitle = "Done", isComplete = true }
                }
            }
        };
        var allComplete = provider.Read(new DelusionStats { Id = 1 });
        Check(allComplete.Available && allComplete.Quests.Count == 0,
            "an all-completed list must be available with zero active quests");
        Check(allComplete.Completed != null && allComplete.Completed.Count == 1
            && allComplete.Completed[0].Id == "done-only",
            "an all-completed list must return the completed quests");

        ResetStubs();
    }

    private static void ProviderUnavailableCases()
    {
        ResetStubs();
        var provider = new QuestSnapshotProvider();
        var stats = new DelusionStats { Id = 2 };

        // Missing DelusionTasks.instance.
        DelusionTasks.instance = null;
        var missingInstance = provider.Read(stats);
        Check(!missingInstance.Available, "missing DelusionTasks instance must be unavailable");
        Check(missingInstance.Quests.Count == 0, "unavailable snapshot must have no quests");
        Check(missingInstance.Completed != null && missingInstance.Completed.Count == 0, "unavailable snapshot must have no completed quests");
        Check(!string.IsNullOrEmpty(missingInstance.Reason), "unavailable snapshot must include a reason");
        Check(missingInstance.Reason == "quest data unavailable", "missing tasks reason must be reported");

        // Missing playerTasks.
        DelusionTasks.instance = new DelusionTasks { playerTasks = null };
        var missingPlayerTasks = provider.Read(stats);
        Check(!missingPlayerTasks.Available && missingPlayerTasks.Quests.Count == 0,
            "missing playerTasks must be unavailable");
        Check(missingPlayerTasks.Reason == "quest data unavailable", "missing playerTasks reason must be reported");

        // Missing taskDataList.
        DelusionTasks.instance = new DelusionTasks
        {
            playerTasks = new TaskData { taskDataList = null }
        };
        var missingList = provider.Read(stats);
        Check(!missingList.Available && missingList.Quests.Count == 0,
            "missing taskDataList must be unavailable");
        Check(missingList.Reason == "quest data unavailable", "missing taskDataList reason must be reported");

        // QuestSnapshot.Unavailable carries the supplied reason and empty quests.
        var unavailable = QuestSnapshot.Unavailable("custom");
        Check(!unavailable.Available && unavailable.Quests.Count == 0 && unavailable.Reason == "custom",
            "QuestSnapshot.Unavailable must carry the reason with an empty quest list");
        Check(unavailable.Completed != null && unavailable.Completed.Count == 0,
            "QuestSnapshot.Unavailable must have an empty completed quest list");

        ResetStubs();
    }

    private static void ProviderExceptionSafety()
    {
        ResetStubs();
        var provider = new QuestSnapshotProvider();
        var stats = new DelusionStats { Id = 3 };

        // A throwing task read degrades to an unavailable snapshot instead of escaping.
        DelusionTasks.instance = new DelusionTasks { throwOnPlayerTasksRead = true };
        var failed = provider.Read(stats);
        Check(!failed.Available && failed.Quests.Count == 0, "a throwing task read must degrade to unavailable");
        Check(failed.Reason == "quest read failed", "a throwing task read must report the read failure reason");

        // A throwing sprite database only blanks the icon; the quest list itself remains available.
        var db = new DelusionItemDatabase
        {
            returnSpriteHandler = _ => throw new InvalidOperationException("sprite database exploded")
        };
        DelusionItemDatabase.instance = db;
        DelusionTasks.instance = new DelusionTasks
        {
            playerTasks = new TaskData
            {
                taskDataList = new List<GameTask>
                {
                    new GameTask
                    {
                        taskID = "q1", taskTitle = "Title", taskSpriteID = "BOOM",
                        activeStage = new TaskStage { stageDescription = "Desc" }
                    }
                }
            }
        };
        var snapshot = provider.Read(stats);
        Check(snapshot.Available, "a throwing icon lookup must not make quests unavailable");
        Check(snapshot.Quests.Count == 1 && snapshot.Quests[0].Id == "q1", "quest data must still be read");
        Check(snapshot.Quests[0].Icon == "", "a throwing icon lookup must produce an empty icon");

        ResetStubs();
    }

    private static void IconCacheSharesBySpriteRefAndInvalidatesByContextAndClear()
    {
        ResetStubs();
        var db = new DelusionItemDatabase();
        db.SetSprite("SHARED", MakeSprite("SharedIcon", 8, 8, 50));
        DelusionItemDatabase.instance = db;
        DelusionTasks.instance = new DelusionTasks
        {
            playerTasks = new TaskData
            {
                taskDataList = new List<GameTask>
                {
                    new GameTask { taskID = "a", taskTitle = "A", taskSpriteID = "SHARED" },
                    new GameTask { taskID = "b", taskTitle = "B", taskSpriteID = "SHARED" }
                }
            }
        };

        var provider = new QuestSnapshotProvider();
        var stats1 = new DelusionStats { Id = 7 };
        int readsBefore = Texture2D.Reads;
        int callsBefore = db.returnSpriteCalls;

        var first = provider.Read(stats1);
        Check(first.Available && first.Quests.Count == 2, "both quests must be read");
        Check(first.Quests[0].Icon.StartsWith("data:image/png;base64,"), "icon must be generated");
        Check(first.Quests[1].Icon == first.Quests[0].Icon, "same sprite ref must share the icon");
        Check(Texture2D.Reads == readsBefore + 1, "same sprite ref across multiple quests must read the texture once");
        Check(db.returnSpriteCalls == callsBefore + 1, "same sprite ref across multiple quests must query the database once");

        // Repeated read in the same context reuses the cached icon.
        provider.Read(stats1);
        Check(Texture2D.Reads == readsBefore + 1, "repeated read in the same context must use the icon cache");
        Check(db.returnSpriteCalls == callsBefore + 1, "repeated read must not query the sprite database again");

        // A different context (new GetInstanceID) invalidates the cache.
        var stats2 = new DelusionStats { Id = 8 };
        var secondContext = provider.Read(stats2);
        Check(secondContext.Quests[0].Icon == first.Quests[0].Icon, "re-extracted icon must match");
        Check(Texture2D.Reads == readsBefore + 2, "a different context must re-read the icon texture once");
        Check(db.returnSpriteCalls == callsBefore + 2, "a different context must query the database again");

        // Clear() invalidates the cache even for the same context.
        provider.Clear();
        provider.Read(stats2);
        Check(Texture2D.Reads == readsBefore + 3, "Clear must invalidate the icon cache");
        Check(db.returnSpriteCalls == callsBefore + 3, "Clear must force a new database lookup");

        ResetStubs();
    }

    private static void MissingIconIsRetriedWhenDatabaseOrSpriteAppears()
    {
        ResetStubs();
        var stats = new DelusionStats { Id = 9 };
        var provider = new QuestSnapshotProvider();
        DelusionTasks.instance = new DelusionTasks
        {
            playerTasks = new TaskData
            {
                taskDataList = new List<GameTask>
                {
                    new GameTask
                    {
                        taskID = "late", taskTitle = "Late icon", taskSpriteID = "LATE_ICON",
                        activeStage = new TaskStage { stageDescription = "Wait" }
                    }
                }
            }
        };

        // Database not created yet: empty icon, no caching.
        DelusionItemDatabase.instance = null;
        var beforeDatabase = provider.Read(stats);
        Check(beforeDatabase.Available && beforeDatabase.Quests.Count == 1, "quest must still be available");
        Check(beforeDatabase.Quests[0].Icon == "", "missing database must yield an empty icon");

        // Database exists but the sprite is not loaded yet: the missing result must be retried.
        var db = new DelusionItemDatabase();
        DelusionItemDatabase.instance = db;
        int beforeSprite = Texture2D.Reads;
        var missingSprite = provider.Read(stats);
        Check(missingSprite.Quests[0].Icon == "", "missing sprite must yield an empty icon");
        Check(db.returnSpriteCalls == 1, "missing sprite must be looked up");
        var missingAgain = provider.Read(stats);
        Check(missingAgain.Quests[0].Icon == "", "still-missing sprite must stay empty");
        Check(db.returnSpriteCalls == 2, "a missing icon must not be cached");
        Check(Texture2D.Reads == beforeSprite, "missing sprite must not read any texture");

        // The sprite appears later: the next read must pick it up.
        db.SetSprite("LATE_ICON", MakeSprite("LateIcon", 8, 8, 60));
        var resolved = provider.Read(stats);
        Check(resolved.Quests[0].Icon.StartsWith("data:image/png;base64,"), "late sprite must be used once it appears");
        Check(Texture2D.Reads == beforeSprite + 1, "late sprite must be read from the texture once");
        Check(db.returnSpriteCalls == 3, "late sprite must be resolved with one more database lookup");

        // Once resolved, the non-empty icon is cached.
        var cached = provider.Read(stats);
        Check(cached.Quests[0].Icon == resolved.Quests[0].Icon, "late icon must remain stable");
        Check(db.returnSpriteCalls == 3, "resolved icon must be cached");
        Check(Texture2D.Reads == beforeSprite + 1, "resolved icon must not be re-read from the texture");

        ResetStubs();
    }

    private static void Comparer()
    {
        var quest = new QuestItem("q1", "Title", "Description", "data:image/png;base64,ICON");
        var a = new QuestSnapshot(true, new[] { quest });
        var b = new QuestSnapshot(true, new[] { new QuestItem("q1", "Title", "Description", "data:image/png;base64,ICON") });
        Check(QuestSnapshotComparer.StructuralEquals(a, b), "structurally equal snapshots with new lists must compare equal");
        Check(QuestSnapshotComparer.StructuralEquals(a, a), "identical reference must compare equal");
        Check(QuestSnapshotComparer.StructuralEquals(null, null), "two null snapshots must compare equal");
        Check(!QuestSnapshotComparer.StructuralEquals(a, null), "non-null vs null must differ");
        Check(!QuestSnapshotComparer.StructuralEquals(null, a), "null vs non-null must differ");

        Check(!QuestSnapshotComparer.StructuralEquals(a, a with { Available = false }), "availability difference must differ");
        Check(!QuestSnapshotComparer.StructuralEquals(a, a with { Reason = "why" }), "reason difference must differ");
        Check(QuestSnapshotComparer.StructuralEquals(a, a with { Reason = null }), "null reason must compare equal to null reason");
        var withReason = a with { Reason = "why" };
        Check(!QuestSnapshotComparer.StructuralEquals(withReason, withReason with { Reason = null }),
            "non-null vs null reason must differ");
        Check(QuestSnapshotComparer.StructuralEquals(QuestSnapshot.Unavailable(), QuestSnapshot.Unavailable()),
            "equal unavailable snapshots must compare equal");
        Check(!QuestSnapshotComparer.StructuralEquals(QuestSnapshot.Unavailable("a"), QuestSnapshot.Unavailable("b")),
            "different reasons must differ");
        Check(!QuestSnapshotComparer.StructuralEquals(a, new QuestSnapshot(true, Array.Empty<QuestItem>())),
            "quest count difference must differ");
        Check(!QuestSnapshotComparer.StructuralEquals(new QuestSnapshot(true, Array.Empty<QuestItem>()), a),
            "quest count difference (reversed) must differ");
        Check(!QuestSnapshotComparer.StructuralEquals(a, a with { Quests = new[] { quest with { Id = "q2" } } }),
            "quest id difference must differ");
        Check(!QuestSnapshotComparer.StructuralEquals(a, a with { Quests = new[] { quest with { Title = "Other" } } }),
            "quest title difference must differ");
        Check(!QuestSnapshotComparer.StructuralEquals(a, a with { Quests = new[] { quest with { Description = "Other" } } }),
            "quest description difference must differ");
        Check(!QuestSnapshotComparer.StructuralEquals(a, a with { Quests = new[] { quest with { Icon = "data:image/png;base64,OTHER" } } }),
            "quest icon difference must differ");
        Check(!QuestSnapshotComparer.StructuralEquals(a, a with { Completed = new[] { quest } }),
            "completed quest difference must differ");
        Check(QuestSnapshotComparer.StructuralEquals(
            new QuestSnapshot(true, Array.Empty<QuestItem>(), null, new[] { quest }),
            new QuestSnapshot(true, Array.Empty<QuestItem>(), null, new[] { new QuestItem("q1", "Title", "Description", "data:image/png;base64,ICON") })),
            "equal completed quests must compare equal");
        var two = new QuestSnapshot(true, new[]
        {
            new QuestItem("q1", "One", "D1", "I1"),
            new QuestItem("q2", "Two", "D2", "I2")
        });
        var reordered = new QuestSnapshot(true, new[]
        {
            new QuestItem("q2", "Two", "D2", "I2"),
            new QuestItem("q1", "One", "D1", "I1")
        });
        Check(!QuestSnapshotComparer.StructuralEquals(two, reordered), "quest order difference must differ");
        Check(QuestSnapshotComparer.StructuralEquals(two, two with
        {
            Quests = new[]
            {
                new QuestItem("q1", "One", "D1", "I1"),
                new QuestItem("q2", "Two", "D2", "I2")
            }
        }), "equal quests in the same order must compare equal");
    }

    private static void Serializer()
    {
        var available = new QuestSnapshot(true, new[]
        {
            new QuestItem("q2", "Second", "Desc B", "data:image/png;base64,BB"),
            new QuestItem("q1", "First", "Desc A", "")
        }, null, new[]
        {
            new QuestItem("c1", "Done", "Desc C", "data:image/png;base64,CC")
        });
        using (var doc = JsonDocument.Parse(StateSerializer.SerializeQuestState(available)))
        {
            var root = doc.RootElement;
            Check(root.GetProperty("v").GetInt32() == 1, "quest_state v must be 1");
            Check(root.GetProperty("type").GetString() == "quest_state", "quest_state type must be quest_state");
            Check(root.GetProperty("available").GetBoolean(), "available must be true");
            Check(root.TryGetProperty("reason", out var reason) && reason.ValueKind == JsonValueKind.Null,
                "null reason must be serialized as JSON null");
            var quests = root.GetProperty("quests");
            Check(quests.GetArrayLength() == 2, "available snapshot must serialize all quests in order");
            Check(quests[0].GetProperty("id").GetString() == "q2", "first quest id/order must be preserved");
            Check(quests[0].GetProperty("title").GetString() == "Second", "title must be serialized");
            Check(quests[0].GetProperty("description").GetString() == "Desc B", "description must be serialized");
            Check(quests[0].GetProperty("icon").GetString() == "data:image/png;base64,BB", "icon must be serialized");
            Check(quests[1].GetProperty("id").GetString() == "q1", "second quest id/order must be preserved");
            Check(quests[1].GetProperty("title").GetString() == "First", "second title must be serialized");
            Check(quests[1].GetProperty("description").GetString() == "Desc A", "second description must be serialized");
            Check(quests[1].GetProperty("icon").GetString() == "", "empty icon must be serialized as empty string");
            var completed = root.GetProperty("completed");
            Check(completed.GetArrayLength() == 1, "available snapshot must serialize the completed quests");
            Check(completed[0].GetProperty("id").GetString() == "c1", "completed quest id must be serialized");
            Check(completed[0].GetProperty("title").GetString() == "Done", "completed title must be serialized");
            Check(completed[0].GetProperty("description").GetString() == "Desc C", "completed description must be serialized");
            Check(completed[0].GetProperty("icon").GetString() == "data:image/png;base64,CC", "completed icon must be serialized");
        }

        var noCompleted = new QuestSnapshot(true, new[] { new QuestItem("q1", "First", "Desc A", "") });
        using (var doc = JsonDocument.Parse(StateSerializer.SerializeQuestState(noCompleted)))
            Check(doc.RootElement.GetProperty("completed").GetArrayLength() == 0,
                "missing completed list must serialize as completed []");

        var unavailable = QuestSnapshot.Unavailable("quest data unavailable");
        using (var doc = JsonDocument.Parse(StateSerializer.SerializeQuestState(unavailable)))
        {
            var root = doc.RootElement;
            Check(root.GetProperty("v").GetInt32() == 1, "unavailable v must be 1");
            Check(root.GetProperty("type").GetString() == "quest_state", "unavailable type must be quest_state");
            Check(!root.GetProperty("available").GetBoolean(), "unavailable available must be false");
            Check(root.GetProperty("reason").GetString() == "quest data unavailable", "reason must be serialized");
            Check(root.GetProperty("quests").GetArrayLength() == 0, "unavailable must serialize quests []");
            Check(root.GetProperty("completed").GetArrayLength() == 0, "unavailable must serialize completed []");
        }

        // Even if a caller supplies quests on an unavailable snapshot, the wire form must keep quests [].
        var inconsistent = new QuestSnapshot(false, new[] { new QuestItem("q1", "T", "D", "I") }, null);
        using (var doc = JsonDocument.Parse(StateSerializer.SerializeQuestState(inconsistent)))
        {
            var root = doc.RootElement;
            Check(!root.GetProperty("available").GetBoolean(), "inconsistent snapshot must remain unavailable");
            Check(root.GetProperty("quests").GetArrayLength() == 0, "unavailable snapshot must always serialize quests []");
            Check(root.GetProperty("completed").GetArrayLength() == 0, "unavailable snapshot must always serialize completed []");
            Check(root.TryGetProperty("reason", out var reason) && reason.ValueKind == JsonValueKind.Null,
                "unavailable snapshot with null reason must serialize reason as JSON null");
        }
    }

    private static Sprite MakeSprite(string name, int width, int height, int id) => new()
    {
        name = name,
        Id = id,
        texture = new Texture { Id = id + 100, width = width, height = height },
        textureRect = new Rect(0, 0, width, height)
    };

    private static void ResetStubs()
    {
        DelusionTasks.instance = null;
        DelusionItemDatabase.instance = null;
    }
}
