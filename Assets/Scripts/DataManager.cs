using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.InputSystem;

[Serializable]
public class TaskStatus
{
    public bool completed;
}

[Serializable]
public class PhotoTask
{
    public bool completed;
    public string path;
}

[Serializable]
public class QuizQuestion
{
    public string question;
    public List<string> answers;
    // Which answer is the right one (0 = the first in the list). Missing in older data = 0.
    public int correctIndex;
}

[Serializable]
public class QuizTask
{
    public bool completed;
    public List<QuizQuestion> questions;
}

[Serializable]
public class RewardTask
{
    public bool completed;
    public string reward;
    // XP the player gets for finishing this quest. Optional in places.json; 0 / missing = LevelSystem.DefaultQuestXp.
    public int xp;
}

[Serializable]
public class PlaceTasks
{
    public TaskStatus arrive;
    public PhotoTask photo;
    public QuizTask quiz;
    public RewardTask reward;
}

[Serializable]
public class PlaceData
{
    public string id;
    public string name;
    public string description;
    public string link;
    public double lat;
    public double lon;
    public List<string> categories;
    public int area;
    public string image;
    public bool locked;
    public PlaceTasks tasks;
    // true once the XP + reward of this route were paid out: after a reset the route can be played again, but pays nothing new
    public bool rewardsClaimed;

    // Self-updating property: checks completion only for tasks actually present in the JSON
    public bool completed
    {
        get
        {
            if (tasks == null) return false;

            bool hasAtLeastOneTask = false;

            if (tasks.arrive != null)
            {
                hasAtLeastOneTask = true;
                if (!tasks.arrive.completed) return false;
            }

            if (tasks.photo != null && tasks.photo.path != null)
            {
                hasAtLeastOneTask = true;
                if (!tasks.photo.completed) return false;
            }

            if (tasks.quiz != null && tasks.quiz.questions != null && tasks.quiz.questions.Count > 0)
            {
                hasAtLeastOneTask = true;
                if (!tasks.quiz.completed) return false;
            }

            if (tasks.reward != null && tasks.reward.reward != null)
            {
                hasAtLeastOneTask = true;
                if (!tasks.reward.completed) return false;
            }

            return hasAtLeastOneTask;
        }
    }
}

[Serializable]
public class PlaceDatabase
{
    public List<PlaceData> places;
}

[Serializable]
public class StampItem
{
    public string color;
    public string path;
    public int amount;
    // When each single copy was collected (unix seconds, UTC), same order as the copies. Older saves have none (see BackfillStampDates).
    public List<long> obtained = new List<long>();
    // Where each single copy came from (same order), e.g. "Reward for HKUST Jockey Club Hall" or "From a loot box". "" = unknown (older saves).
    public List<string> sources = new List<string>();
}

[Serializable]
public class InventoryData
{
    // Start values for a brand-new inventory (an existing inventory.dat keeps its own numbers)
    public int gold = 1630;
    public int gems = 56;
    // Player level: "level" starts at 1, "xp" is the XP collected INSIDE the current level (0 .. XpForNextLevel - 1).
    // Saved together with the rest. An old inventory.dat without these fields gets the defaults below.
    public int level = 1;
    public int xp = 0;
    // Id of a chest that was bought in the shop but not opened yet (empty = none)
    public string pendingChest = "";
    public List<StampItem> stamps = new List<StampItem>();
}

public class DataManager : MonoBehaviour
{
    // Singleton instance so other scripts can access it easily anywhere
    public static DataManager Instance { get; private set; }
    public PlaceDatabase placeDatabase;
    private string savePath;

    [Header("Inventory State")]
    public InventoryData inventory = new InventoryData();
    private string inventorySavePath;
    
    // Simple encryption key & salt configuration for offline storage security
    private readonly byte[] encryptionKey = Encoding.UTF8.GetBytes("A3f9#K2p$9vL1zQ8"); // Must be 16, 24, or 32 bytes (16 bytes here)
    private readonly byte[] encryptionIV = Encoding.UTF8.GetBytes("8ZqL1vP9#k2F3a6%");  // Must be 16 bytes

    [Header("Testing")]
    [Tooltip("Editor only: marks arrive/photo/quiz of every place as completed on load, so only 'reward' is left to click. Turn OFF when done testing.")]
    public bool debugCompleteAllButReward = false;
    [Tooltip("Every start sets gold and gems to the values below, overriding the saved inventory. Turn OFF before release.")]
    public bool debugForceStartCurrency = true;
    private const int DebugStartGold = 1630;
    private const int DebugStartGems = 56;
    [Header("Current State")]
    public string lastScene = "Home";
    public string currentScene = "Home";
    public int selectedArea = -1;
    public string selectedCategory = "";
    public string selectedPlaceId = "";

    // One-shot request from another scene (e.g. the shop): "open the album on the stamps tab and show this stamp".
    // Not serialized on purpose: it only lives until the album has read it.
    [NonSerialized] private bool albumStampRequested;
    [NonSerialized] private string albumStampColor;
    [NonSerialized] private string albumStampPath;

    public void RequestAlbumStamp(string color, string path)
    {
        albumStampRequested = true;
        albumStampColor = color;
        albumStampPath = path;
    }

    /// <summary>
    /// Switches to the album tab (same bookkeeping as the bottom menu) and asks it to show the given stamp.
    /// Used by the "See in album" button after a new stamp (quest reward and chest).
    /// </summary>
    public void OpenAlbumOnStamp(string color, string path)
    {
        RequestAlbumStamp(color, path);

        selectedArea = -1;
        selectedCategory = "";
        selectedPlaceId = "";
        lastScene = currentScene;
        currentScene = "Album";
        SceneManager.LoadScene("Album");
    }

    /// <summary>Returns true once per request and clears it, so a later album visit opens normally.</summary>
    public bool ConsumeAlbumStampRequest(out string color, out string path)
    {
        color = albumStampColor;
        path = albumStampPath;

        bool wasRequested = albumStampRequested;
        albumStampRequested = false;
        albumStampColor = null;
        albumStampPath = null;
        return wasRequested;
    }

    void Awake()
    {
        // 1. Singleton Enforcement: Ensure only one DataManager exists
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject); // Survives scene changes!

        // 2. Set up save paths for Android (persistentDataPath)
        savePath = Path.Combine(Application.persistentDataPath, "places_save.json");
        inventorySavePath = Path.Combine(Application.persistentDataPath, "inventory.dat");

        // 3. Load game data and secure inventory on app startup
        LoadData();
        LoadInventory();
    }

    public void LoadData()
    {
        if (File.Exists(savePath))
        {
            string json = File.ReadAllText(savePath);
            placeDatabase = JsonUtility.FromJson<PlaceDatabase>(json);
            Debug.Log($"Loaded place data from persistent storage: {savePath}.");
            RefreshPlacePicturesFromResources();
        }
        else
        {
            TextAsset jsonFile = Resources.Load<TextAsset>("places");
            if (jsonFile != null)
            {
                placeDatabase = JsonUtility.FromJson<PlaceDatabase>(jsonFile.text);
                Debug.Log("Loaded default place data from Resources.");
            }
            else
            {
                Debug.LogError("Places JSON file not found in Resources!");
                placeDatabase = new PlaceDatabase { places = new List<PlaceData>() };
            }
        }

#if UNITY_EDITOR
        ResetAllTasksOnce();
        // Switched off for good: the checkbox may still be ticked on the DataManager in the open Home scene (that value
        // lives in the scene, not in the code default), and it marked all steps as done on every start.
        // if (debugCompleteAllButReward) CompleteAllButRewardForTesting();
#endif
    }

#if UNITY_EDITOR
    // TEMP (Editor only, runs ONCE): old test runs saved every step as completed. This clears them in the save file,
    // so the steps have to be done again. To run it again, change the key (..._1 -> ..._2) or delete it in PlayerPrefs.
    private const string TasksResetKey = "DataManager.TasksResetOnce_3";

    private void ResetAllTasksOnce()
    {
        if (PlayerPrefs.HasKey(TasksResetKey)) return;
        if (placeDatabase == null || placeDatabase.places == null) return;

        foreach (PlaceData place in placeDatabase.places)
        {
            if (place.tasks == null) continue;
            if (place.tasks.arrive != null) place.tasks.arrive.completed = false;
            if (place.tasks.photo != null) place.tasks.photo.completed = false;
            if (place.tasks.quiz != null) place.tasks.quiz.completed = false;
            if (place.tasks.reward != null) place.tasks.reward.completed = false;
        }

        SaveData();
        PlayerPrefs.SetInt(TasksResetKey, 1);
        PlayerPrefs.Save();
        Debug.LogWarning("DataManager: all quest steps were reset once (Editor only).");
    }
#endif

    // The save file is an old copy of places.json (progress included). Pictures are not progress, so they always
    // come from the current places.json in Resources: changing "image" there works without deleting the save.
    private void RefreshPlacePicturesFromResources()
    {
        TextAsset jsonFile = Resources.Load<TextAsset>("places");
        if (jsonFile == null || placeDatabase == null || placeDatabase.places == null) return;

        PlaceDatabase fresh = JsonUtility.FromJson<PlaceDatabase>(jsonFile.text);
        if (fresh == null || fresh.places == null) return;

        foreach (PlaceData saved in placeDatabase.places)
        {
            PlaceData current = fresh.places.Find(p => p.id == saved.id);
            if (current == null) continue;
            saved.image = current.image;

            // Quiz questions are content, not progress: changes in places.json also reach an existing save
            if (saved.tasks != null && saved.tasks.quiz != null && current.tasks != null && current.tasks.quiz != null)
                saved.tasks.quiz.questions = current.tasks.quiz.questions;
        }
    }

    // TEMP (testing only): lets you click straight on the reward step to see the stamp pop-up animation.
    private void CompleteAllButRewardForTesting()
    {
        if (placeDatabase == null || placeDatabase.places == null) return;

        foreach (PlaceData place in placeDatabase.places)
        {
            if (place.tasks == null) continue;
            if (place.tasks.arrive != null) place.tasks.arrive.completed = true;
            if (place.tasks.photo != null) place.tasks.photo.completed = true;
            if (place.tasks.quiz != null) place.tasks.quiz.completed = true;
            if (place.tasks.reward != null) place.tasks.reward.completed = false;
        }
        Debug.LogWarning("DataManager: debugCompleteAllButReward is ON - all tasks except 'reward' are marked as completed (Editor only).");
    }

    public void SaveData()
    {
        string json = JsonUtility.ToJson(placeDatabase, true);
        File.WriteAllText(savePath, json);
        // Debug.Log("Place game data saved.");
    }

    #region Secure Inventory Methods

    public void LoadInventory()
    {
        if (File.Exists(inventorySavePath))
        {
            try
            {
                byte[] encryptedBytes = File.ReadAllBytes(inventorySavePath);
                string json = DecryptStringFromBytes(encryptedBytes, encryptionKey, encryptionIV);
                inventory = JsonUtility.FromJson<InventoryData>(json);
                Debug.Log("Loaded secure inventory successfully.");
            }
            catch (Exception e)
            {
                Debug.LogError($"Failed to load inventory securely, initializing default. Error: {e.Message}");
                inventory = new InventoryData();
            }
        }
        else
        {
            inventory = new InventoryData();
            SaveInventory();
        }

        // Testing: every app start begins with the same currency, no matter what is saved
        if (debugForceStartCurrency)
        {
            inventory.gold = DebugStartGold;
            inventory.gems = DebugStartGems;
        }
    }

    public void SaveInventory()
    {
        try
        {
            string json = JsonUtility.ToJson(inventory);
            byte[] encryptedBytes = EncryptStringToBytes(json, encryptionKey, encryptionIV);
            File.WriteAllBytes(inventorySavePath, encryptedBytes);
            Debug.Log("Secure inventory saved.");
        }
        catch (Exception e)
        {
            Debug.LogError($"Failed to save inventory securely: {e.Message}");
        }
    }

    // Helper: Add or remove Gold
    public void AddGold(int amount)
    {
        inventory.gold += amount;
        SaveInventory();
    }

    public bool SpendGold(int amount)
    {
        if (inventory.gold >= amount)
        {
            inventory.gold -= amount;
            SaveInventory();
            return true;
        }
        return false;
    }

    // Helper: Add or remove Gems
    public void AddGems(int amount)
    {
        inventory.gems += amount;
        SaveInventory();
    }

    public bool SpendGems(int amount)
    {
        if (inventory.gems >= amount)
        {
            inventory.gems -= amount;
            SaveInventory();
            return true;
        }
        return false;
    }

    // Helper: Player level
    /// <summary>
    /// Adds XP. If a level is full, the player moves up (also several levels at once), gets gold + gems for
    /// every new level and the left-over XP counts for the next level. Saves once at the end.
    /// </summary>
    public XpResult AddXp(int amount)
    {
        XpResult result = new XpResult();
        if (amount <= 0) return result;

        inventory.level = Mathf.Max(1, inventory.level);
        inventory.xp += amount;

        while (inventory.xp >= LevelSystem.XpForNextLevel(inventory.level))
        {
            inventory.xp -= LevelSystem.XpForNextLevel(inventory.level);
            inventory.level++;

            int gold = LevelSystem.GoldReward(inventory.level);
            int gems = LevelSystem.GemReward(inventory.level);
            inventory.gold += gold;
            inventory.gems += gems;

            result.levelsGained++;
            result.gold += gold;
            result.gems += gems;
        }

        SaveInventory();
        return result;
    }

    // Helper: Manage Stamps
    public void AddStamp(string color, string path, int amount, string source = "")
    {
        StampItem existingStamp = inventory.stamps.Find(s => s.color == color && s.path == path);
        if (existingStamp != null)
        {
            existingStamp.amount += amount;
        }
        else
        {
            existingStamp = new StampItem { color = color, path = path, amount = amount };
            inventory.stamps.Add(existingStamp);
        }

        // every new copy gets the current time (copies from before the dates existed are filled in first, so the order stays right)
        if (existingStamp.obtained == null) existingStamp.obtained = new List<long>();
        long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        while (existingStamp.obtained.Count < existingStamp.amount - amount) existingStamp.obtained.Add(now);
        for (int i = 0; i < amount; i++) existingStamp.obtained.Add(now);

        // ... and where it came from (older copies without a source get "")
        if (existingStamp.sources == null) existingStamp.sources = new List<string>();
        while (existingStamp.sources.Count < existingStamp.amount - amount) existingStamp.sources.Add("");
        for (int i = 0; i < amount; i++) existingStamp.sources.Add(source ?? "");

        SaveInventory();
    }

    // Stamps collected before the dates existed have no date: they get "now" once, so the album can sort everything.
    public void BackfillStampDates()
    {
        bool changed = false;
        long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        foreach (StampItem stamp in inventory.stamps)
        {
            if (stamp == null) continue;
            if (stamp.obtained == null) stamp.obtained = new List<long>();
            while (stamp.obtained.Count < stamp.amount)
            {
                stamp.obtained.Add(now);
                changed = true;
            }
        }
        if (changed) SaveInventory();
    }

    public const string SourceLegacyRoute = "From a route";
    public const string SourceLootBox = "From a loot box";

    // True for stamps that were paid out by a route ("Reward for <route name>", or the guess for older stamps)
    public static bool IsRouteSource(string source)
    {
        return !string.IsNullOrEmpty(source) && (source.StartsWith("Reward for") || source == SourceLegacyRoute);
    }

    // Stamps collected before the sources were saved have none. Fill them in ONCE with a best guess, so the album does not
    // call them all "loot box": the finished pictures (stamp-1, stamp-2 ...) came from routes, the plain frames from chests.
    // New stamps always get their real source when they are added (route name or loot box).
    public void BackfillStampSources()
    {
        bool changed = false;
        foreach (StampItem stamp in inventory.stamps)
        {
            if (stamp == null) continue;
            if (stamp.sources == null) stamp.sources = new List<string>();
            while (stamp.sources.Count < stamp.amount) { stamp.sources.Add(""); changed = true; }

            string guess = System.Text.RegularExpressions.Regex.IsMatch(stamp.path ?? "", @"^stamp-\d") ? SourceLegacyRoute : SourceLootBox;
            for (int i = 0; i < stamp.sources.Count; i++)
            {
                if (!string.IsNullOrEmpty(stamp.sources[i])) continue;
                stamp.sources[i] = guess;
                changed = true;
            }
        }
        if (changed) SaveInventory();
    }
    public bool RemoveStamp(string color, string path, int amount)
    {
        StampItem existingStamp = inventory.stamps.Find(s => s.color == color && s.path == path);
        if (existingStamp != null && existingStamp.amount >= amount)
        {
            existingStamp.amount -= amount;
            // the newest copies go first
            if (existingStamp.obtained != null)
            {
                int remove = Mathf.Min(amount, existingStamp.obtained.Count);
                existingStamp.obtained.RemoveRange(existingStamp.obtained.Count - remove, remove);
            }
            if (existingStamp.sources != null)
            {
                int removeSources = Mathf.Min(amount, existingStamp.sources.Count);
                existingStamp.sources.RemoveRange(existingStamp.sources.Count - removeSources, removeSources);
            }
            if (existingStamp.amount <= 0)
            {
                inventory.stamps.Remove(existingStamp);
            }
            SaveInventory();
            return true;
        }
        return false;
    }

    public void ClaimReward(string rewardString, string source = "")
    {
        if (string.IsNullOrEmpty(rewardString)) return;

        // Split multiple rewards separated by ';'
        string[] rewardEntries = rewardString.Split(';');

        foreach (string entry in rewardEntries)
        {
            string[] parts = entry.Split(':');
            if (parts.Length < 2) continue;

            string rewardType = parts[0].ToLower();

            switch (rewardType)
            {
                case "gold":
                    if (int.TryParse(parts[1], out int goldAmount))
                    {
                        AddGold(goldAmount);
                    }
                    break;

                case "gems":
                    if (int.TryParse(parts[1], out int gemsAmount))
                    {
                        AddGems(gemsAmount);
                    }
                    break;

                case "stamp":
                    // Format expected: stamp : color : path : amount
                    if (parts.Length >= 4)
                    {
                        string color = parts[1];
                        string path = parts[2];
                        if (int.TryParse(parts[3], out int stampAmount))
                        {
                            AddStamp(color, path, stampAmount, source);
                            if (PopUpManager.Instance != null) {
                                PopUpManager.Instance.StampPopUp(color, path);
                            }
                        }
                    }
                    break;

                default:
                    Debug.LogWarning($"Unknown reward type encountered: {rewardType}");
                    break;
            }
        }

        Debug.Log($"Successfully claimed reward: {rewardString}");
    }

    #endregion

    #region AES Encryption Helpers

    private byte[] EncryptStringToBytes(string plainText, byte[] Key, byte[] IV)
    {
        if (string.IsNullOrEmpty(plainText)) throw new ArgumentNullException("plainText");
        if (Key == null || Key.Length <= 0) throw new ArgumentNullException("Key");
        if (IV == null || IV.Length <= 0) throw new ArgumentNullException("IV");

        using (Aes aesAlg = Aes.Create())
        {
            aesAlg.Key = Key;
            aesAlg.IV = IV;

            ICryptoTransform encryptor = aesAlg.CreateEncryptor(aesAlg.Key, aesAlg.IV);

            using (MemoryStream msEncrypt = new MemoryStream())
            {
                using (CryptoStream csEncrypt = new CryptoStream(msEncrypt, encryptor, CryptoStreamMode.Write))
                {
                    using (StreamWriter swEncrypt = new StreamWriter(csEncrypt))
                    {
                        swEncrypt.Write(plainText);
                    }
                    return msEncrypt.ToArray();
                }
            }
        }
    }

    private string DecryptStringFromBytes(byte[] cipherTextBytes, byte[] Key, byte[] IV)
    {
        if (cipherTextBytes == null || cipherTextBytes.Length <= 0) throw new ArgumentNullException("cipherTextBytes");
        if (Key == null || Key.Length <= 0) throw new ArgumentNullException("Key");
        if (IV == null || IV.Length <= 0) throw new ArgumentNullException("IV");

        using (Aes aesAlg = Aes.Create())
        {
            aesAlg.Key = Key;
            aesAlg.IV = IV;

            ICryptoTransform decryptor = aesAlg.CreateDecryptor(aesAlg.Key, aesAlg.IV);

            using (MemoryStream msDecrypt = new MemoryStream(cipherTextBytes))
            {
                using (CryptoStream csDecrypt = new CryptoStream(msDecrypt, decryptor, CryptoStreamMode.Read))
                {
                    using (StreamReader srDecrypt = new StreamReader(csDecrypt))
                    {
                        return srDecrypt.ReadToEnd();
                    }
                }
            }
        }
    }

    #endregion

    void Update()
    {
        if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
        {
            GoBack();
        }
    }

    public void GoBack()
    {
        if (!string.IsNullOrEmpty(selectedPlaceId))
        {
            selectedPlaceId = "";
            SceneManager.LoadScene("ByCategoryScene");
        }
        else if (!string.IsNullOrEmpty(selectedCategory) && selectedArea != -1)
        {
            selectedCategory = "";
            SceneManager.LoadScene("ByAreaScene");
        }
        else if (!string.IsNullOrEmpty(selectedCategory) && selectedArea == -1)
        {
            selectedCategory = "";
            SceneManager.LoadScene(currentScene);
        }
        else if (selectedArea != -1) {
            selectedArea = -1;
            SceneManager.LoadScene(currentScene);
        }
        else if (lastScene != currentScene)
        {
            selectedArea = -1;
            currentScene = lastScene;
            SceneManager.LoadScene(lastScene);
        }
    }
}