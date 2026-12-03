#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Localization;
using UnityEngine;
using UnityEngine.Localization.Tables;

/// <summary>
/// Sorts a String Table Collection's entries by key and reports, per language, entries that share
/// the same localized text (e.g. two characters both displayed as "Alex").
/// </summary>
public class LocalizationTableCheckerWindow : EditorWindow
{
    private const string DefaultCollection = "Names";

    [Serializable]
    public class Collision
    {
        public string value;
        public List<string> keys = new();
    }

    [Serializable]
    public class LocaleResult
    {
        public string locale;
        public List<Collision> collisions = new();
        public List<string> missingKeys = new();
    }

    [SerializeField] private string _collectionName = DefaultCollection;
    [SerializeField] private List<LocaleResult> _results = new();
    [SerializeField] private bool _hasResults;
    [SerializeField] private string _status;
    [SerializeField] private List<string> _foldouts = new();
    private Vector2 _scroll;

    [MenuItem("Tools/Sudoku Killers/Localization Table Checker")]
    public static void Open() => GetWindow<LocalizationTableCheckerWindow>("Localization Checker");

    private void OnGUI()
    {
        var collections = LocalizationEditorSettings.GetStringTableCollections().OrderBy(c => c.TableCollectionName).ToList();
        if (collections.Count == 0)
        {
            EditorGUILayout.HelpBox("No String Table Collections found.", MessageType.Info);
            return;
        }

        var names = collections.Select(c => c.TableCollectionName).ToArray();
        int idx = Array.IndexOf(names, _collectionName);
        if (idx < 0) idx = Math.Max(0, Array.IndexOf(names, DefaultCollection));

        EditorGUI.BeginChangeCheck();
        idx = EditorGUILayout.Popup("Table Collection", idx, names);
        if (EditorGUI.EndChangeCheck() || _collectionName != names[idx])
        {
            _collectionName = names[idx];
            _hasResults = false;
            _status = null;
        }
        var collection = collections[idx];

        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("Sort Entries by Key")) SortByKey(collection);
            if (GUILayout.Button("Check Collisions")) Check(collection);
        }

        if (!string.IsNullOrEmpty(_status))
            EditorGUILayout.HelpBox(_status, MessageType.None);

        if (!_hasResults) return;

        _scroll = EditorGUILayout.BeginScrollView(_scroll);
        foreach (var r in _results)
        {
            bool bad = r.collisions.Count > 0;
            string label = $"{(bad ? "⚠" : "✓")}  {r.locale}  —  {(bad ? r.collisions.Count + " collision(s)" : "no collisions")}";
            bool open = _foldouts.Contains(r.locale) || (bad && !_foldouts.Contains("!" + r.locale));
            bool now = EditorGUILayout.Foldout(open, label, true);
            if (now != open)
            {
                _foldouts.Remove(r.locale); _foldouts.Remove("!" + r.locale);
                _foldouts.Add(now ? r.locale : "!" + r.locale);
            }
            if (!now) continue;

            EditorGUI.indentLevel++;
            foreach (var c in r.collisions)
                EditorGUILayout.HelpBox($"\"{c.value}\"  ←  {string.Join(", ", c.keys)}", MessageType.Warning);
            if (r.missingKeys.Count > 0)
                EditorGUILayout.HelpBox($"Missing translation: {string.Join(", ", r.missingKeys)}", MessageType.Info);
            EditorGUI.indentLevel--;
        }
        EditorGUILayout.EndScrollView();
    }

    private void SortByKey(StringTableCollection collection)
    {
        var shared = collection.SharedData;
        var entries = shared.Entries;
        int Cmp(SharedTableData.SharedTableEntry a, SharedTableData.SharedTableEntry b)
            => string.Compare(a.Key, b.Key, StringComparison.OrdinalIgnoreCase);

        bool sorted = true;
        for (int i = 1; i < entries.Count && sorted; i++)
            if (Cmp(entries[i - 1], entries[i]) > 0) sorted = false;

        if (sorted)
        {
            _status = $"'{collection.TableCollectionName}' is already sorted by key.";
        }
        else
        {
            Undo.RecordObject(shared, "Sort Localization Keys");
            // Stable sort (List.Sort is not) so equal keys keep their relative order.
            var ordered = entries.OrderBy(e => e.Key, StringComparer.OrdinalIgnoreCase).ToList();
            entries.Clear();
            entries.AddRange(ordered);
            EditorUtility.SetDirty(shared);
            AssetDatabase.SaveAssets();
            _status = $"Sorted {entries.Count} entries of '{collection.TableCollectionName}' by key.";
        }
        Check(collection);
    }

    private void Check(StringTableCollection collection)
    {
        _results = FindCollisions(collection);
        _hasResults = true;
        int total = _results.Sum(r => r.collisions.Count);
        if (string.IsNullOrEmpty(_status) || !_status.StartsWith("Sorted") && !_status.Contains("already"))
            _status = null;
        Debug.Log(total == 0
            ? $"[Localization Checker] '{collection.TableCollectionName}': no collisions."
            : $"[Localization Checker] '{collection.TableCollectionName}': {total} collision(s) found.");
        Repaint();
    }

    /// <summary>Per-locale list of keys whose localized text is identical (trimmed, case-insensitive).</summary>
    public static List<LocaleResult> FindCollisions(StringTableCollection collection)
    {
        var shared = collection.SharedData;
        var results = new List<LocaleResult>();
        foreach (var table in collection.StringTables)
        {
            var res = new LocaleResult { locale = table.LocaleIdentifier.Code };
            var groups = new Dictionary<string, Collision>(StringComparer.InvariantCultureIgnoreCase);

            foreach (var entry in shared.Entries)
            {
                string value = table.GetEntry(entry.Id)?.Value?.Trim();
                if (string.IsNullOrEmpty(value)) { res.missingKeys.Add(entry.Key); continue; }
                if (!groups.TryGetValue(value, out var c))
                    groups[value] = c = new Collision { value = value };
                c.keys.Add(entry.Key);
            }

            res.collisions = groups.Values.Where(c => c.keys.Count > 1).OrderBy(c => c.value).ToList();
            results.Add(res);
        }
        return results;
    }
}
#endif
