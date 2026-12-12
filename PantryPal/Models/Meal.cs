using System;
using System.Collections.Generic;

namespace PantryPal.Models;

public partial class Meal
{
    public int MealId { get; set; }

    public string MealName { get; set; } = null!;

    public virtual ICollection<ScheduledMeal> ScheduledMeals { get; set; } = new List<ScheduledMeal>();
}
