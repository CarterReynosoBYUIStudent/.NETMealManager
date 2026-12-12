namespace PantryPal.Services;

/// <summary>A recipe as shown on the meal plan page.</summary>
public sealed record PlanRecipe(
    int RecipeId,
    string Name,
    int TimeMinutes,
    string? ImageUrl,
    string ImageClass,
    int OwnerId,
    int BaseServings);

/// <summary>Unsaved/loaded copy of a single week of the meal plan.</summary>
public sealed class WeekDraft
{
    public Dictionary<(DateOnly Date, int MealId), List<PlanRecipe>> Slots { get; } = new();

    /// <summary>True when the draft differs from what is in the database.</summary>
    public bool IsDirty { get; set; }
}

/// <summary>
/// Holds meal plan edits in memory so they survive navigating to other pages.
/// Register as Scoped (one instance per Blazor Server circuit):
///     builder.Services.AddScoped&lt;MealPlanDraftState&gt;();
/// Nothing here touches the database; the page's "Save Calendar" button does that.
/// </summary>
public sealed class MealPlanDraftState
{
    private readonly Dictionary<DateOnly, WeekDraft> _weeks = new();

    public int? UserId { get; private set; }

    /// <summary>The week the user was last looking at.</summary>
    public DateOnly? SelectedWeek { get; set; }

    public bool HasUnsavedChanges => _weeks.Values.Any(week => week.IsDirty);

    public IReadOnlyList<KeyValuePair<DateOnly, WeekDraft>> DirtyWeeks =>
        _weeks.Where(pair => pair.Value.IsDirty).ToList();

    /// <summary>Discards the draft if it belongs to a different user than the one signed in.</summary>
    public void EnsureUser(int userId)
    {
        if (UserId == userId) return;
        Clear();
        UserId = userId;
    }

    public WeekDraft? GetWeek(DateOnly weekStart) =>
        _weeks.TryGetValue(weekStart, out var week) ? week : null;

    public void SetWeek(DateOnly weekStart, WeekDraft week) => _weeks[weekStart] = week;

    public void Clear()
    {
        _weeks.Clear();
        SelectedWeek = null;
        UserId = null;
    }
}
