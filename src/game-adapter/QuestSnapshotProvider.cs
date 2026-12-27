using System.Collections.Generic;
using DreadDelusionCompanion.Domain;

namespace DreadDelusionCompanion.GameAdapter;

/// <summary>
/// Reads the active (incomplete) and completed quests from the game's journal list
/// (<c>DelusionTasks.instance.playerTasks.taskDataList</c>), preserving the game's list order in
/// each list. Each quest icon is resolved through
/// <c>DelusionItemDatabase.instance.ReturnSprite(taskSpriteID)</c> and encoded as a PNG data URL,
/// cached by sprite reference for the current game context.
/// </summary>
internal sealed class QuestSnapshotProvider
{
    private readonly Dictionary<string, string> _icons = new(StringComparer.Ordinal);
    private int _contextId;

    public void Clear() { _icons.Clear(); _contextId = 0; }

    public QuestSnapshot Read(DelusionStats component)
    {
        try
        {
            int contextId = component?.GetInstanceID() ?? 0;
            if (_contextId != contextId) { _icons.Clear(); _contextId = contextId; }
            var tasks = DelusionTasks.instance;
            var playerTasks = tasks?.playerTasks;
            var list = playerTasks?.taskDataList;
            if (list == null) return QuestSnapshot.Unavailable("quest data unavailable");
            var quests = new List<QuestItem>();
            var completed = new List<QuestItem>();
            int count = list.Count;
            for (int i = 0; i < count; i++)
            {
                var task = list[i];
                if (task == null) continue;
                string id = task.taskID ?? "";
                string title = task.taskTitle ?? "";
                string description = task.activeStage?.stageDescription ?? "";
                string icon = ResolveIcon(task.taskSpriteID);
                var item = new QuestItem(id, title, description, icon);
                if (task.isComplete) completed.Add(item);
                else quests.Add(item);
            }
            return new QuestSnapshot(true, quests, null, completed);
        }
        catch (Exception)
        {
            return QuestSnapshot.Unavailable("quest read failed");
        }
    }

    private string ResolveIcon(string? spriteRef)
    {
        string key = spriteRef ?? "";
        if (_icons.TryGetValue(key, out var cached)) return cached;
        string result = "";
        if (!string.IsNullOrEmpty(key))
        {
            try
            {
                var database = DelusionItemDatabase.instance;
                var sprite = database?.ReturnSprite(key);
                if (sprite != null)
                {
                    var rgba = SpritePixelReader.TryRead(sprite, out int width, out int height);
                    if (rgba != null)
                        result = PngEncoder.DataUrl(width, height, rgba, System.IO.Compression.CompressionLevel.Optimal);
                }
            }
            catch { result = ""; }
        }
        // Cache only real icons: a missing database/sprite early after a load must be retried once
        // the game data is parsed instead of staying blank for the whole context.
        if (result.Length > 0) _icons[key] = result;
        return result;
    }
}
