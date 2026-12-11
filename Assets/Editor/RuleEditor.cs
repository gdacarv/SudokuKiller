using System;
using System.Linq;
using UnityEditor;

/// <summary>
/// Inspector for any Rule asset: the type's [RuleDescription], the default fields,
/// then the other assets of the same rule type.
/// </summary>
[CustomEditor(typeof(Rule), true)]
[CanEditMultipleObjects]
public class RuleEditor : Editor
{
    static bool _showSiblings = true; // shared so the foldout stays as left when switching between rules

    Rule[] _siblings;

    void OnEnable() => EditorApplication.projectChanged += OnProjectChanged;
    void OnDisable() => EditorApplication.projectChanged -= OnProjectChanged;

    void OnProjectChanged()
    {
        _siblings = null; // rescanned on the next draw
        Repaint();
    }

    public override void OnInspectorGUI()
    {
        var attribute = (RuleDescriptionAttribute)Attribute.GetCustomAttribute(target.GetType(), typeof(RuleDescriptionAttribute));
        if (attribute != null)
            EditorGUILayout.HelpBox(attribute.Text, MessageType.Info);

        DrawDefaultInspector();

        if (targets.Length == 1)
            DrawSiblings();
    }

    void DrawSiblings()
    {
        _siblings ??= FindSiblings();

        EditorGUILayout.Space();
        var typeName = ObjectNames.NicifyVariableName(target.GetType().Name);
        _showSiblings = EditorGUILayout.Foldout(_showSiblings, $"Other {typeName} assets ({_siblings.Length})", true);
        if (!_showSiblings) return;

        using (new EditorGUI.IndentLevelScope())
        {
            if (_siblings.Length == 0)
                EditorGUILayout.LabelField("No other assets of this type.");

            // Disabled = read-only; clicking still pings the asset, double-clicking selects it.
            using (new EditorGUI.DisabledScope(true))
                foreach (var rule in _siblings)
                    if (rule != null)
                        EditorGUILayout.ObjectField(rule, typeof(Rule), false);
        }
    }

    Rule[] FindSiblings()
    {
        var type = target.GetType();
        return AssetDatabase.FindAssets($"t:{type.Name}")
            .Select(guid => AssetDatabase.LoadAssetAtPath<Rule>(AssetDatabase.GUIDToAssetPath(guid)))
            .Where(rule => rule != null && rule != target && rule.GetType() == type)
            .OrderBy(rule => rule.name)
            .ToArray();
    }
}
