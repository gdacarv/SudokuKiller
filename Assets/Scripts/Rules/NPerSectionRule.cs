using System.Collections.Generic;
using UnityEngine;

[RuleDescription("Limits entities matching Tags per section. The count is of OTHERS in my section (not me), and only applies if I match Tags.\nExample: Less Than 1 = at most one per section.")]
[CreateAssetMenu(menuName = "SudoKillers/Rules/N Per Section")]
public class NPerSectionRule : Rule
{
    public List<GridEntity.TagEntry> tags = new();
    public int n = 1;
    public ComparisonMode comparison = ComparisonMode.LessThan;

    public override bool CanPlace(GridManager manager, Draggable draggable, int row, int col)
    {
        int section = manager.GetSection(row, col);
        if (section == -1) return true;
        if (!draggable.Entity.MatchesAll(tags)) return true;
        return Compare(manager.CountMatchesInSection(section, tags, draggable), comparison, n);
    }
}
