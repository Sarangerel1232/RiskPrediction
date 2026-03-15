// ============================================================
//  Models/AppDbContext.cs
// ============================================================

using Microsoft.EntityFrameworkCore;
using StudentRISK.DataAccess.Models;

namespace StudentRISK.DataAccess
{
    public class AppDbContext : DbContext
    {
        public DbSet<Department> Departments { get; set; }
        public DbSet<Semester> Semesters { get; set; }
        public DbSet<Student> Students { get; set; }
        public DbSet<Course> Courses { get; set; }
        public DbSet<GradeConversionRule> GradeConversionRules { get; set; }
        public DbSet<Enrollment> Enrollments { get; set; }
        public DbSet<SemesterGPASummary> SemesterGPASummaries { get; set; }
        public DbSet<RiskPrediction> RiskPredictions { get; set; }

        public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);

            // ----------------------------------------------------
            // Department
            // ----------------------------------------------------
            modelBuilder.Entity<Department>(e =>
            {
                e.HasIndex(d => d.Code).IsUnique();
            });

            // ----------------------------------------------------
            // Student
            // ----------------------------------------------------
            modelBuilder.Entity<Student>(e =>
            {
                e.HasIndex(s => s.NeptunCode).IsUnique();
                e.HasIndex(s => s.Email).IsUnique();

                e.HasOne(s => s.Department)
                 .WithMany(d => d.Students)
                 .HasForeignKey(s => s.DepartmentID)
                 .OnDelete(DeleteBehavior.Restrict);
            });

            // ----------------------------------------------------
            // Course
            // ----------------------------------------------------
            modelBuilder.Entity<Course>(e =>
            {
                e.HasIndex(c => c.CourseCode).IsUnique();

                e.HasOne(c => c.Department)
                 .WithMany(d => d.Courses)
                 .HasForeignKey(c => c.DepartmentID)
                 .OnDelete(DeleteBehavior.Restrict);
            });

            // ----------------------------------------------------
            // GradeConversionRule
            // ----------------------------------------------------
            modelBuilder.Entity<GradeConversionRule>(e =>
            {
                e.HasOne(g => g.Course)
                 .WithMany()
                 .HasForeignKey(g => g.CourseID)
                 .OnDelete(DeleteBehavior.Restrict)
                 .IsRequired(false);

                e.HasOne(g => g.Department)
                 .WithMany()
                 .HasForeignKey(g => g.DepartmentID)
                 .OnDelete(DeleteBehavior.Restrict)
                 .IsRequired(false);
            });

            // ----------------------------------------------------
            // Enrollment  — composite unique (Student, Course, Semester)
            // ----------------------------------------------------
            modelBuilder.Entity<Enrollment>(e =>
            {
                e.HasIndex(en => new { en.StudentID, en.CourseID, en.SemesterID }).IsUnique();

                e.HasOne(en => en.Student)
                 .WithMany(s => s.Enrollments)
                 .HasForeignKey(en => en.StudentID)
                 .OnDelete(DeleteBehavior.Restrict);

                e.HasOne(en => en.Course)
                 .WithMany(c => c.Enrollments)
                 .HasForeignKey(en => en.CourseID)
                 .OnDelete(DeleteBehavior.Restrict);

                e.HasOne(en => en.Semester)
                 .WithMany(s => s.Enrollments)
                 .HasForeignKey(en => en.SemesterID)
                 .OnDelete(DeleteBehavior.Restrict);
            });

            // ----------------------------------------------------
            // SemesterGPASummary — composite unique (Student, Semester)
            // ----------------------------------------------------
            modelBuilder.Entity<SemesterGPASummary>(e =>
            {
                e.HasIndex(g => new { g.StudentID, g.SemesterID }).IsUnique();

                e.HasOne(g => g.Student)
                 .WithMany(s => s.GPASummaries)
                 .HasForeignKey(g => g.StudentID)
                 .OnDelete(DeleteBehavior.Restrict);

                e.HasOne(g => g.Semester)
                 .WithMany(s => s.GPASummaries)
                 .HasForeignKey(g => g.SemesterID)
                 .OnDelete(DeleteBehavior.Restrict);
            });

            // ----------------------------------------------------
            // RiskPrediction
            // ----------------------------------------------------
            modelBuilder.Entity<RiskPrediction>(e =>
            {
                e.HasOne(r => r.Student)
                 .WithMany(s => s.RiskPredictions)
                 .HasForeignKey(r => r.StudentID)
                 .OnDelete(DeleteBehavior.Restrict);

                e.HasOne(r => r.Semester)
                 .WithMany(s => s.RiskPredictions)
                 .HasForeignKey(r => r.SemesterID)
                 .OnDelete(DeleteBehavior.Restrict);
            });
        }
    }
}
