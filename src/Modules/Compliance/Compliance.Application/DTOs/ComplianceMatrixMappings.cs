using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Application.Queries.GetComplianceMatrix;

namespace SmartSolutionsLab.PharmaTraining.Modules.Compliance.Application.DTOs;

public static class ComplianceMatrixMappings
{
    extension(ComplianceMatrix matrix)
    {
        /// <summary>The matrix with one page of its rows; the columns and the tallies cover every row.</summary>
        public ComplianceMatrixDto ToDto(
            Page page,
            PageSize pageSize)
        {
            Ensure.That(matrix).IsNotNull();
            Ensure.That(page).IsNotNull();
            Ensure.That(pageSize).IsNotNull();

            var rows = matrix.Rows
                .Skip(page.Skip(pageSize))
                .Take(pageSize.Value)
                .Select(row => row.ToDto());
            return new ComplianceMatrixDto(
                [.. matrix.Courses.Select(course => course.ToDto())],
                new PagedResult<ComplianceMatrixRowDto>([.. rows], matrix.Rows.Count, page.Value, pageSize.Value),
                matrix.Tally.Assignments.Value,
                matrix.Tally.Compliant.Value,
                matrix.Tally.Overdue.Value,
                matrix.Tally.Open.Value,
                matrix.Tally.ComplianceRate?.Value);
        }
    }

    extension(ComplianceMatrixCourse course)
    {
        public ComplianceMatrixCourseDto ToDto()
        {
            Ensure.That(course).IsNotNull();

            return new ComplianceMatrixCourseDto(
                course.Course.Value,
                course.Title.Value,
                course.Tally.Assignments.Value,
                course.Tally.Compliant.Value,
                course.Tally.Overdue.Value,
                course.Tally.ComplianceRate?.Value);
        }
    }

    extension(ComplianceMatrixRow row)
    {
        public ComplianceMatrixRowDto ToDto()
        {
            Ensure.That(row).IsNotNull();

            return new ComplianceMatrixRowDto(
                row.Member.Person.Value,
                row.Member.Name?.Value,
                row.Member.JobFunction.ToDto(),
                [.. row.Cells.Select(cell => cell.ToDto())]);
        }
    }

    extension(ComplianceMatrixCell cell)
    {
        public ComplianceMatrixCellDto ToDto()
        {
            Ensure.That(cell).IsNotNull();

            return new ComplianceMatrixCellDto(
                cell.Course.Value,
                cell.Assignment.Value,
                cell.State.ToDto(),
                cell.DueDate.Value,
                cell.LastCompletedOn?.Value,
                cell.ValidUntil?.Value);
        }
    }
}
