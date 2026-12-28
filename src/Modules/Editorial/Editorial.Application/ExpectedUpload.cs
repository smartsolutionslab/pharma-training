namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application;

/// <summary>
/// What a blob uploaded under an issued name must be (<see cref="IssuedUploads.AcceptAsync"/>): its content type, its
/// largest size, and how many of its leading bytes tell whether it starts as expected.
/// </summary>
public sealed record ExpectedUpload(
    UploadContentType ContentType,
    UploadSize MaxBytes,
    UploadSignature Signature);
