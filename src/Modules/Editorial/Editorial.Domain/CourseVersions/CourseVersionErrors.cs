namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;

/// <summary>
/// Everything the CourseVersion aggregate refuses, each with its own code; the Application maps them to an ApiError.
/// A step of the workflow refuses with the same records as a <see cref="CourseVersionWorkflowError"/>, through
/// <see cref="Workflow"/>.
/// </summary>
public static class CourseVersionErrors
{
    public static DomainError NotADraft(
        CourseVersionIdentifier version,
        CourseVersionStatus status) => new NotADraft(version, status);

    public static DomainError NotInReview(
        CourseVersionIdentifier version,
        CourseVersionStatus status) => new NotInReview(version, status);

    public static DomainError NotPublished(
        CourseVersionIdentifier version,
        CourseVersionStatus status) => new NotPublished(version, status);

    public static DomainError ChapterNotFound(
        CourseVersionIdentifier version,
        ChapterIdentifier chapter) => new ChapterNotFound(version, chapter);

    public static DomainError FileInUse(
        CourseVersionIdentifier version,
        BlobReference file) => new FileInUse(version, file);

    public static DomainError OrderDoesNotMatchChapters(CourseVersionIdentifier version) => new OrderDoesNotMatchChapters(version);

    public static DomainError QuestionNotFound(
        CourseVersionIdentifier version,
        QuestionIdentifier question) => new QuestionNotFound(version, question);

    public static DomainError NoChapters(CourseVersionIdentifier version) => new NoChapters(version);

    public static DomainError TestIncomplete(
        CourseVersionIdentifier version,
        QuestionCount expected,
        QuestionCount actual) => new TestIncomplete(version, expected, actual);

    public static DomainError TooManyQuestions(CourseVersionIdentifier version) => new TooManyQuestions(version);

    public static DomainError TooFewQuestions(QuestionCount requested) => new TooFewQuestions(requested);

    public static DomainError QuestionNotApproved(
        CourseVersionIdentifier version,
        QuestionIdentifier question) => new QuestionNotApproved(version, question);

    public static DomainError QuestionAlreadyApproved(
        CourseVersionIdentifier version,
        QuestionIdentifier question) => new QuestionAlreadyApproved(version, question);

    public static DomainError FourEyesRequired(CourseVersionIdentifier version) => new FourEyesRequired(version);

    public static DomainError PublisherApprovedQuestions(CourseVersionIdentifier version) => new PublisherApprovedQuestions(version);

    public static DomainError TooFewAnswers(QuestionIdentifier question) => new TooFewAnswers(question);

    public static DomainError SingleChoiceNeedsOneCorrect(QuestionIdentifier question) => new SingleChoiceNeedsOneCorrect(question);

    public static DomainError MultipleChoiceNeedsACorrect(QuestionIdentifier question) => new MultipleChoiceNeedsACorrect(question);

    /// <summary>
    /// The refusals of the workflow (<see cref="CourseVersion.SubmitForReview"/>, <see cref="CourseVersion.ReturnToDraft"/>,
    /// <see cref="CourseVersion.Publish"/>, <see cref="CourseVersion.Retire"/>): the same records, each returned as the
    /// <see cref="CourseVersionWorkflowError"/> those steps fail with.
    /// </summary>
    public static class Workflow
    {
        public static CourseVersionWorkflowError NotADraft(
            CourseVersionIdentifier version,
            CourseVersionStatus status) => new NotADraft(version, status);

        public static CourseVersionWorkflowError NotInReview(
            CourseVersionIdentifier version,
            CourseVersionStatus status) => new NotInReview(version, status);

        public static CourseVersionWorkflowError NotPublished(
            CourseVersionIdentifier version,
            CourseVersionStatus status) => new NotPublished(version, status);

        public static CourseVersionWorkflowError NoChapters(CourseVersionIdentifier version) => new NoChapters(version);

        public static CourseVersionWorkflowError DescriptionMissing(CourseVersionIdentifier version) => new DescriptionMissing(version);

        public static CourseVersionWorkflowError TestIncomplete(
            CourseVersionIdentifier version,
            QuestionCount expected,
            QuestionCount actual) => new TestIncomplete(version, expected, actual);

        public static CourseVersionWorkflowError TooManyQuestions(CourseVersionIdentifier version) => new TooManyQuestions(version);

        public static CourseVersionWorkflowError QuestionNotApproved(
            CourseVersionIdentifier version,
            QuestionIdentifier question) => new QuestionNotApproved(version, question);

        public static CourseVersionWorkflowError FourEyesRequired(CourseVersionIdentifier version) => new FourEyesRequired(version);

        public static CourseVersionWorkflowError PublisherApprovedQuestions(CourseVersionIdentifier version) => new PublisherApprovedQuestions(version);

        public static CourseVersionWorkflowError TooFewAnswers(QuestionIdentifier question) => new TooFewAnswers(question);

        public static CourseVersionWorkflowError SingleChoiceNeedsOneCorrect(QuestionIdentifier question) => new SingleChoiceNeedsOneCorrect(question);

        public static CourseVersionWorkflowError MultipleChoiceNeedsACorrect(QuestionIdentifier question) => new MultipleChoiceNeedsACorrect(question);
    }
}
