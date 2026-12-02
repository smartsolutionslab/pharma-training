namespace SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Courses;

/// <summary>
/// A course version's description, as Editorial sent it. Kept as it was sent, untrimmed, as <see cref="CourseTitle"/>
/// is; never blank, never longer than Editorial allows a description to be, and never holding a NUL character, which
/// PostgreSQL refuses.
/// </summary>
public sealed record CourseDescription : IValueObject<string>
{
    /// <summary>Editorial's own maximum for a course's description, in UTF-16 code units.</summary>
    public const int MaxLength = 500;

    private CourseDescription(string value) => Value = value;

    public string Value { get; }

    public static CourseDescription From(string value)
    {
        Ensure.That(value).IsNotNullOrWhiteSpace().HasMaxLength(MaxLength).Satisfies(
            text => !text.Contains('\0', StringComparison.Ordinal),
            "must not contain a NUL character.");
        return new CourseDescription(value);
    }

    public override string ToString() => Value;
}
