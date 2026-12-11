using UnityEngine;

[RuleDescription("I must be in the section with id Target Section.")]
[CreateAssetMenu(menuName = "SudoKillers/Rules/In Section")]
public class InSectionRule : Rule
{
    public int targetSection;

    public override bool CanPlace(GridManager manager, Draggable target, int row, int col)
        => manager.GetSection(row, col) == targetSection;
}
