namespace WorkRestTimeBalancer.Core;

/// <summary>Категория упражнения: глаза, руки или тело.</summary>
public enum ExerciseCategory
{
    Eyes,
    Hands,
    Body,
}

/// <summary>
/// Одно упражнение из локального набора: название, описание, длительность и
/// категория. Набор поставляется с приложением и доступен офлайн.
/// </summary>
public sealed class Exercise : IEquatable<Exercise>
{
    public Exercise(
        string id,
        string name,
        string description,
        TimeSpan duration,
        ExerciseCategory category)
    {
        ArgumentNullException.ThrowIfNull(id);
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(description);
        Id = id;
        Name = name;
        Description = description;
        Duration = duration;
        Category = category;
    }

    /// <summary>Стабильный идентификатор: по нему экран отличает упражнения.</summary>
    public string Id { get; }

    public string Name { get; }

    public string Description { get; }

    public TimeSpan Duration { get; }

    public ExerciseCategory Category { get; }

    public bool Equals(Exercise? other) => other is not null && string.Equals(other.Id, Id, StringComparison.Ordinal);

    public override bool Equals(object? obj) => Equals(obj as Exercise);

    public override int GetHashCode() => StringComparer.Ordinal.GetHashCode(Id);

    public static bool operator ==(Exercise? left, Exercise? right) =>
        left is null ? right is null : left.Equals(right);

    public static bool operator !=(Exercise? left, Exercise? right) => !(left == right);

    public override string ToString() => $"Exercise({Id})";
}
