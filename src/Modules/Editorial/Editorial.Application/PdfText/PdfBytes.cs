namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.PdfText;

/// <summary>The bytes of a PDF the module read whole from its storage, for a reader to take its text from.</summary>
public sealed record PdfBytes : IValueObject<ReadOnlyMemory<byte>>
{
    private PdfBytes(ReadOnlyMemory<byte> value) => Value = value;

    public ReadOnlyMemory<byte> Value { get; }

    public static PdfBytes From(ReadOnlyMemory<byte> value) => new(value);
}
