// ============================================================
//  BusinessLogic/AnalyticsService.cs
//  Uses GradePoint (1-5 BME scale) and SemesterGPASummary table
// ============================================================

using Microsoft.EntityFrameworkCore;
using StudentRISK.DataAccess;
using StudentRISK.DataAccess.Models;

namespace StudentRISK.BusinessLogic
{
    public class AnalyticsService
    {
        private readonly AppDbContext _context;

        public AnalyticsService(AppDbContext context) => _context = context;

        // --------------------------------------------------------
        // GPA from live Enrollments (real-time, credit-weighted)
        // --------------------------------------------------------
        public async Task<double> CalculateSemesterGPA(int studentId, int semesterId)
        {
            var enrollments = await _context.Enrollments
                .Include(e => e.Course)
                .Where(e => e.StudentID == studentId
                         && e.SemesterID == semesterId
                         && e.GradePoint != null
                         && e.Course != null)
                .ToListAsync();

            if (!enrollments.Any()) return 0.0;

            double totalPoints = enrollments.Sum(e => (double)e.GradePoint!.Value * e.Course!.Credits);
            double totalCredits = enrollments.Sum(e => (double)e.Course!.Credits);

            return totalCredits == 0 ? 0.0 : Math.Round(totalPoints / totalCredits, 2);
        }

        public async Task<double> CalculateCumulativeGPA(int studentId)
        {
            var enrollments = await _context.Enrollments
                .Include(e => e.Course)
                .Where(e => e.StudentID == studentId
                         && e.GradePoint != null
                         && e.Course != null)
                .ToListAsync();

            if (!enrollments.Any()) return 0.0;

            double totalPoints = enrollments.Sum(e => (double)e.GradePoint!.Value * e.Course!.Credits);
            double totalCredits = enrollments.Sum(e => (double)e.Course!.Credits);

            return totalCredits == 0 ? 0.0 : Math.Round(totalPoints / totalCredits, 2);
        }

        // --------------------------------------------------------
        // GPA Trend — one entry per semester with enrollment data
        // --------------------------------------------------------
        public async Task<List<SemesterGPAPoint>> GetGPATrend(int studentId)
        {
            // Prefer pre-computed summaries (fast path)
            var summaries = await _context.SemesterGPASummaries
                .Include(g => g.Semester)
                .Where(g => g.StudentID == studentId)
                .OrderBy(g => g.Semester!.StartDate)
                .ToListAsync();

            if (summaries.Any())
            {
                return summaries.Select(g => new SemesterGPAPoint
                {
                    SemesterName = g.Semester!.Name,
                    AcademicYear = g.Semester.AcademicYear,
                    WeightedGPA = (double)g.WeightedGPA,
                    TotalCreditsAttempted = g.TotalCreditsAttempted,
                    TotalCreditsEarned = g.TotalCreditsEarned,
                    CoursesEnrolled = g.CoursesEnrolled,
                    CoursesFailed = g.CoursesFailed,
                    AvgAttendanceRate = g.AvgAttendanceRate.HasValue
                                               ? (double)g.AvgAttendanceRate.Value : null
                }).ToList();
            }

            // Fallback: compute on-the-fly from Enrollments
            var semesters = await _context.Semesters
                .OrderBy(s => s.StartDate)
                .ToListAsync();

            var trend = new List<SemesterGPAPoint>();
            foreach (var sem in semesters)
            {
                double gpa = await CalculateSemesterGPA(studentId, sem.SemesterID);
                if (gpa > 0)
                    trend.Add(new SemesterGPAPoint
                    {
                        SemesterName = sem.Name,
                        AcademicYear = sem.AcademicYear,
                        WeightedGPA = gpa
                    });
            }
            return trend;
        }

        // --------------------------------------------------------
        // Full Student Profile
        // --------------------------------------------------------
        public async Task<StudentProfileDto?> GetStudentProfile(int studentId)
        {
            var student = await _context.Students
                .Include(s => s.Department)
                .Include(s => s.Enrollments)
                    .ThenInclude(e => e.Course)
                .Include(s => s.Enrollments)
                    .ThenInclude(e => e.Semester)
                .Include(s => s.GPASummaries)
                    .ThenInclude(g => g.Semester)
                .Include(s => s.RiskPredictions)
                    .ThenInclude(r => r.Semester)
                .FirstOrDefaultAsync(s => s.StudentID == studentId);

            if (student == null) return null;

            var cumulativeGPA = await CalculateCumulativeGPA(studentId);
            var gpaTrend = await GetGPATrend(studentId);

            var latestRisk = student.RiskPredictions
                .OrderByDescending(r => r.PredictedAt)
                .FirstOrDefault();

            return new StudentProfileDto
            {
                StudentID = student.StudentID,
                NeptunCode = student.NeptunCode,
                Name = student.Name,
                Email = student.Email,
                Major = student.Major,
                Department = student.Department?.Name ?? "",
                DepartmentCode = student.Department?.Code ?? "",
                EnrollmentYear = student.EnrollmentYear,
                IsActive = student.IsActive,
                CumulativeGPA = cumulativeGPA,
                GPATrend = gpaTrend,

                TotalCreditsAttempted = student.Enrollments
                    .Where(e => e.GradePoint != null)
                    .Sum(e => e.Course?.Credits ?? 0),

                TotalCreditsEarned = student.Enrollments
                    .Where(e => e.GradePoint >= 2)
                    .Sum(e => e.Course?.Credits ?? 0),

                TotalCoursesFailed = student.Enrollments
                    .Count(e => e.GradePoint == 1),

                AvgAttendanceRate = student.Enrollments
                    .Where(e => e.AttendanceRate.HasValue)
                    .Select(e => (double?)e.AttendanceRate)
                    .DefaultIfEmpty(null)
                    .Average(),

                LatestRiskLevel = latestRisk?.RiskLevel,
                LatestRiskScore = latestRisk.HasValue() ? (double?)latestRisk!.RiskScore : null,
                RiskTopFactor1 = latestRisk?.TopFactor1,
                RiskTopFactor2 = latestRisk?.TopFactor2,
                RiskTopFactor3 = latestRisk?.TopFactor3,

                Enrollments = student.Enrollments
                    .OrderByDescending(e => e.Semester?.StartDate)
                    .Select(e => new EnrollmentSummaryDto
                    {
                        CourseCode = e.Course?.CourseCode ?? "",
                        CourseName = e.Course?.Name ?? "",
                        Credits = e.Course?.Credits ?? 0,
                        SemesterName = e.Semester?.Name ?? "",
                        NumericGrade = e.NumericGrade.HasValue ? (double)e.NumericGrade.Value : null,
                        GradePoint = e.GradePoint,
                        GradeLabel = GradeLabel(e.GradePoint),
                        AttendanceRate = e.AttendanceRate.HasValue ? (double)e.AttendanceRate.Value : null,
                        Status = e.Status
                    }).ToList()
            };
        }

        // --------------------------------------------------------
        // Search students by name or Neptun code
        // --------------------------------------------------------
        public async Task<List<StudentSearchResultDto>> SearchStudents(string query)
        {
            var q = query.Trim().ToLower();

            return await _context.Students
                .Include(s => s.Department)
                .Where(s => s.Name.ToLower().Contains(q)
                         || s.NeptunCode.ToLower().Contains(q)
                         || s.Email.ToLower().Contains(q))
                .Select(s => new StudentSearchResultDto
                {
                    StudentID = s.StudentID,
                    NeptunCode = s.NeptunCode,
                    Name = s.Name,
                    Major = s.Major,
                    Department = s.Department != null ? s.Department.Name : "",
                    EnrollmentYear = s.EnrollmentYear,
                    IsActive = s.IsActive
                })
                .Take(20)
                .ToListAsync();
        }

        // --------------------------------------------------------
        // Department summary overview
        // --------------------------------------------------------
        public async Task<List<DepartmentSummaryDto>> GetDepartmentSummaries()
        {
            return await _context.Departments
                .Include(d => d.Students)
                    .ThenInclude(s => s.GPASummaries)
                .Select(d => new DepartmentSummaryDto
                {
                    DepartmentID = d.DepartmentID,
                    Name = d.Name,
                    Code = d.Code,
                    TotalStudents = d.Students.Count,
                    ActiveStudents = d.Students.Count(s => s.IsActive),
                    AvgGPA = d.Students
                        .SelectMany(s => s.GPASummaries)
                        .Any()
                        ? d.Students.SelectMany(s => s.GPASummaries)
                            .Average(g => (double)g.WeightedGPA)
                        : 0.0
                })
                .ToListAsync();
        }

        // --------------------------------------------------------
        // Helpers
        // --------------------------------------------------------
        private static string GradeLabel(int? gp) => gp switch
        {
            1 => "Fail",
            2 => "Pass",
            3 => "Satisfactory",
            4 => "Good",
            5 => "Excellent",
            _ => "Not Graded"
        };
    }

    // --------------------------------------------------------
    // DTOs
    // --------------------------------------------------------
    public class SemesterGPAPoint
    {
        public string SemesterName { get; set; } = "";
        public string AcademicYear { get; set; } = "";
        public double WeightedGPA { get; set; }
        public int TotalCreditsAttempted { get; set; }
        public int TotalCreditsEarned { get; set; }
        public int CoursesEnrolled { get; set; }
        public int CoursesFailed { get; set; }
        public double? AvgAttendanceRate { get; set; }
    }

    public class StudentProfileDto
    {
        public int StudentID { get; set; }
        public string NeptunCode { get; set; } = "";
        public string Name { get; set; } = "";
        public string Email { get; set; } = "";
        public string Major { get; set; } = "";
        public string Department { get; set; } = "";
        public string DepartmentCode { get; set; } = "";
        public int EnrollmentYear { get; set; }
        public bool IsActive { get; set; }
        public double CumulativeGPA { get; set; }

        public int TotalCreditsAttempted { get; set; }
        public int TotalCreditsEarned { get; set; }
        public int TotalCoursesFailed { get; set; }
        public double? AvgAttendanceRate { get; set; }

        public string? LatestRiskLevel { get; set; }
        public double? LatestRiskScore { get; set; }
        public string? RiskTopFactor1 { get; set; }
        public string? RiskTopFactor2 { get; set; }
        public string? RiskTopFactor3 { get; set; }

        public List<SemesterGPAPoint> GPATrend { get; set; } = new();
        public List<EnrollmentSummaryDto> Enrollments { get; set; } = new();
    }

    public class EnrollmentSummaryDto
    {
        public string CourseCode { get; set; } = "";
        public string CourseName { get; set; } = "";
        public int Credits { get; set; }
        public string SemesterName { get; set; } = "";
        public double? NumericGrade { get; set; }
        public int? GradePoint { get; set; }
        public string GradeLabel { get; set; } = "";
        public double? AttendanceRate { get; set; }
        public string Status { get; set; } = "";
    }

    public class StudentSearchResultDto
    {
        public int StudentID { get; set; }
        public string NeptunCode { get; set; } = "";
        public string Name { get; set; } = "";
        public string Major { get; set; } = "";
        public string Department { get; set; } = "";
        public int EnrollmentYear { get; set; }
        public bool IsActive { get; set; }
    }

    public class DepartmentSummaryDto
    {
        public int DepartmentID { get; set; }
        public string Name { get; set; } = "";
        public string Code { get; set; } = "";
        public int TotalStudents { get; set; }
        public int ActiveStudents { get; set; }
        public double AvgGPA { get; set; }
    }

    // Extension helper for null-check on RiskPrediction
    public static class RiskPredictionExtensions
    {
        public static bool HasValue(this RiskPrediction? r) => r != null;
    }
}
