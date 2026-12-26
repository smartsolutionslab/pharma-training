using System.Linq.Expressions;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.DTOs;

/// <summary>A return of a course version as the module's endpoints answer it.</summary>
public static class CourseVersionReturnMappings
{
    public static Expression<Func<CourseVersionReturn, EditorialCourseVersionReturnDto>> ToDtoExpression() =>
        record => new EditorialCourseVersionReturnDto(
            record.Id.Value,
            record.ReturnedBy.Value,
            record.ReturnedByName == null ? null : record.ReturnedByName.Value,
            record.ReturnedAt.Value,
            record.Reason.Value);

    extension(CourseVersionReturn record)
    {
        public EditorialCourseVersionReturnDto ToDto()
        {
            Ensure.That(record).IsNotNull();

            return new EditorialCourseVersionReturnDto(
                record.Id.Value,
                record.ReturnedBy.Value,
                record.ReturnedByName?.Value,
                record.ReturnedAt.Value,
                record.Reason.Value);
        }
    }
}
