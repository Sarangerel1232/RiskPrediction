// ============================================================
//  Models/Entities.cs
//  All EF Core entity classes matching the new BME DB schema
// ============================================================

using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace StudentRISK.DataAccess.Models
{
    // ------------------------------------------------------------
    // Department
    // ------------------------------------------------------------
    [Table("Departments")]
    public class Department
    {
        [Key]
        public int DepartmentID { get; set; }

        [Required, MaxLength(100)]
        public string Name { get; set; } = "";

        [Required, MaxLength(10)]
        public string Code { get; set; } = "";

        // Navigation
        public ICollection<Student> Students { get; set; } = new List<Student>();
        public ICollection<Course> Courses { get; set; } = new List<Course>();
    }

    // ------------------------------------------------------------
    // Semester
    // ------------------------------------------------------------
    [Table("Semesters")]
    public class Semester
    {
        [Key]
        public int SemesterID { get; set; }

        [Required, MaxLength(50)]
        public string Name { get; set; } = "";

        [Required, MaxLength(20)]
        public string AcademicYear { get; set; } = "";

        public DateTime StartDate { get; set; }
        public DateTime EndDate { get; set; }

        // Navigation
        public ICollection<Enrollment> Enrollments { get; set; } = new List<Enrollment>();
        public ICollection<SemesterGPASummary> GPASummaries { get; set; } = new List<SemesterGPASummary>();
        public ICollection<RiskPrediction> RiskPredictions { get; set; } = new List<RiskPrediction>();
    }

    // ------------------------------------------------------------
    // Student
    // ------------------------------------------------------------
    [Table("Students")]
    public class Student
    {
        [Key]
        public int StudentID { get; set; }

        [Required, MaxLength(10)]
        public string NeptunCode { get; set; } = "";

        [Required, MaxLength(100)]
        public string Name { get; set; } = "";

        [Required, MaxLength(150)]
        public string Email { get; set; } = "";

        public DateTime? DateOfBirth { get; set; }
        public int EnrollmentYear { get; set; }

        [Required, MaxLength(100)]
        public string Major { get; set; } = "";

        public bool IsActive { get; set; } = true;

        // FK
        public int DepartmentID { get; set; }

        // Navigation
        [ForeignKey(nameof(DepartmentID))]
        public Department? Department { get; set; }

        public ICollection<Enrollment> Enrollments { get; set; } = new List<Enrollment>();
        public ICollection<SemesterGPASummary> GPASummaries { get; set; } = new List<SemesterGPASummary>();
        public ICollection<RiskPrediction> RiskPredictions { get; set; } = new List<RiskPrediction>();
    }

    // ------------------------------------------------------------
    // Course
    // ------------------------------------------------------------
    [Table("Courses")]
    public class Course
    {
        [Key]
        public int CourseID { get; set; }

        [Required, MaxLength(20)]
        public string CourseCode { get; set; } = "";

        [Required, MaxLength(150)]
        public string Name { get; set; } = "";

        public int Credits { get; set; }

        [Required, MaxLength(30)]
        public string CourseType { get; set; } = "Lecture";

        // FK
        public int DepartmentID { get; set; }

        // Navigation
        [ForeignKey(nameof(DepartmentID))]
        public Department? Department { get; set; }
        public ICollection<Enrollment> Enrollments { get; set; } = new List<Enrollment>();
    }

    // ------------------------------------------------------------
    // GradeConversionRule
    // ------------------------------------------------------------
    [Table("GradeConversionRules")]
    public class GradeConversionRule
    {
        [Key]
        public int RuleID { get; set; }

        public int? CourseID { get; set; }
        public int? DepartmentID { get; set; }

        public int MinScore { get; set; }
        public int MaxScore { get; set; }
        public int GradePoint { get; set; }

        [Required, MaxLength(20)]
        public string GradeLabel { get; set; } = "";

        // Navigation
        [ForeignKey(nameof(CourseID))]
        public Course? Course { get; set; }
        [ForeignKey(nameof(DepartmentID))]
        public Department? Department { get; set; }
    }

    // ------------------------------------------------------------
    // Enrollment
    // ------------------------------------------------------------
    [Table("Enrollments")]
    public class Enrollment
    {
        [Key]
        public int EnrollmentID { get; set; }

        public int StudentID { get; set; }
        public int CourseID { get; set; }
        public int SemesterID { get; set; }

        [Column(TypeName = "decimal(5,2)")]
        public decimal? NumericGrade { get; set; }   // 0-100 score
        public int? GradePoint { get; set; }   // 1-5 BME scale

        [Column(TypeName = "decimal(5,2)")]
        public decimal? AttendanceRate { get; set; }   // percentage

        public int? TotalSessions { get; set; }
        public int? AttendedSessions { get; set; }

        [Required, MaxLength(20)]
        public string Status { get; set; } = "Active";

        public DateTime EnrolledAt { get; set; } = DateTime.Now;

        // Navigation
        [ForeignKey(nameof(StudentID))]
        public Student? Student { get; set; }
        [ForeignKey(nameof(CourseID))]
        public Course? Course { get; set; }
        [ForeignKey(nameof(SemesterID))]
        public Semester? Semester { get; set; }
    }

    // ------------------------------------------------------------
    // SemesterGPASummary
    // ------------------------------------------------------------
    [Table("SemesterGPASummary")]
    public class SemesterGPASummary
    {
        [Key]
        public int SummaryID { get; set; }

        public int StudentID { get; set; }
        public int SemesterID { get; set; }

        [Column(TypeName = "decimal(4,2)")]
        public decimal WeightedGPA { get; set; }

        public int TotalCreditsAttempted { get; set; }
        public int TotalCreditsEarned { get; set; }
        public int CoursesEnrolled { get; set; }
        public int CoursesFailed { get; set; }

        [Column(TypeName = "decimal(5,2)")]
        public decimal? AvgAttendanceRate { get; set; }

        public DateTime CalculatedAt { get; set; } = DateTime.Now;

        // Navigation
        [ForeignKey(nameof(StudentID))]
        public Student? Student { get; set; }
        [ForeignKey(nameof(SemesterID))]
        public Semester? Semester { get; set; }
    }

    // ------------------------------------------------------------
    // RiskPrediction
    // ------------------------------------------------------------
    [Table("RiskPredictions")]
    public class RiskPrediction
    {
        [Key]
        public int PredictionID { get; set; }

        public int StudentID { get; set; }
        public int SemesterID { get; set; }

        [Required, MaxLength(10)]
        public string RiskLevel { get; set; } = "";   // Low / Medium / High

        [Column(TypeName = "decimal(5,4)")]
        public decimal RiskScore { get; set; }        // 0.0000 - 1.0000

        [MaxLength(200)] public string? TopFactor1 { get; set; }
        [MaxLength(200)] public string? TopFactor2 { get; set; }
        [MaxLength(200)] public string? TopFactor3 { get; set; }

        [Required, MaxLength(20)]
        public string ModelVersion { get; set; } = "v1.0";

        public DateTime PredictedAt { get; set; } = DateTime.Now;

        // Navigation
        [ForeignKey(nameof(StudentID))]
        public Student? Student { get; set; }
        [ForeignKey(nameof(SemesterID))]
        public Semester? Semester { get; set; }
    }
}
