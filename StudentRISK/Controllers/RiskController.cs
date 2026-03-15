// ============================================================
//  Controllers/RiskController.cs
// ============================================================

using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using StudentRISK.BusinessLogic;
using StudentRISK.DataAccess;
using StudentRISK.DataAccess.Models;

namespace StudentRISK.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class RiskController : ControllerBase
    {
        private readonly RiskPredictionService _riskService;
        private readonly AppDbContext _db;

        public RiskController(RiskPredictionService riskService, AppDbContext db)
        {
            _riskService = riskService;
            _db = db;
        }

        // POST api/risk/train
        [HttpPost("train")]
        public IActionResult TrainModel()
        {
            // Only train on students who actually have graded enrollments
            var students = _db.Students
                .Include(s => s.Enrollments)
                    .ThenInclude(e => e.Course)
                .Include(s => s.GPASummaries)
                .Where(s => s.IsActive)
                .ToList()
                .Where(s => s.Enrollments != null &&
                            s.Enrollments.Any(e => e.GradePoint.HasValue && e.Course != null))
                .ToList();

            if (students.Count == 0)
                return BadRequest("No active students with graded enrollments found for training.");

            try
            {
                var evaluation = _riskService.Train(students);
                return Ok(new
                {
                    Message = "Model trained successfully.",
                    TrainingSamples = evaluation.TrainingSamples,
                    MacroAccuracy = evaluation.MacroAccuracy,
                    MicroAccuracy = evaluation.MicroAccuracy,
                    LogLoss = evaluation.LogLoss,
                    ConfusionMatrix = evaluation.ConfusionMatrix,
                    TrainedAt = evaluation.TrainedAt
                });
            }
            catch (Exception ex)
            {
                return StatusCode(500, $"Training failed: {ex.Message}");
            }
        }

        // GET api/risk/evaluation
        [HttpGet("evaluation")]
        public IActionResult GetEvaluation()
        {
            if (!_riskService.IsTrained)
                return BadRequest("Model has not been trained yet. Call POST /api/risk/train first.");

            return Ok(_riskService.LastEvaluation);
        }

        // POST api/risk/predict/{studentId}
        [HttpPost("predict/{studentId}")]
        public async Task<IActionResult> PredictRisk(int studentId,
            [FromQuery] int? semesterId,
            [FromQuery] bool saveToDb = false)
        {
            if (!_riskService.IsTrained)
                return BadRequest("Model not trained. Call POST /api/risk/train first.");

            var student = await _db.Students
                .Include(s => s.Enrollments)
                    .ThenInclude(e => e.Course)
                .Include(s => s.GPASummaries)
                .FirstOrDefaultAsync(s => s.StudentID == studentId);

            if (student == null)
                return NotFound($"Student {studentId} not found.");

            // Guard: skip students with no graded enrollments
            bool hasData = student.Enrollments?
                .Any(e => e.GradePoint.HasValue && e.Course != null) ?? false;

            if (!hasData)
                return Ok(new
                {
                    StudentID = studentId,
                    NeptunCode = student.NeptunCode,
                    Name = student.Name,
                    RiskLevel = "No Data",
                    Probability = 0.0,
                    TopFactor1 = "No graded enrollments found",
                    TopFactor2 = "",
                    TopFactor3 = "",
                    Features = (object?)null,
                    SavedToDb = false
                });

            var features = BuildFeatures(student);
            var prediction = _riskService.Predict(features);

            if (saveToDb)
            {
                int targetSemester = semesterId ?? await GetLatestSemesterIdAsync();

                var record = new RiskPrediction
                {
                    StudentID = studentId,
                    SemesterID = targetSemester,
                    RiskLevel = prediction.Risk,
                    RiskScore = (decimal)prediction.Probability,
                    TopFactor1 = prediction.TopFactor1,
                    TopFactor2 = prediction.TopFactor2,
                    TopFactor3 = prediction.TopFactor3,
                    ModelVersion = "v1.0",
                    PredictedAt = DateTime.Now
                };

                _db.RiskPredictions.Add(record);
                await _db.SaveChangesAsync();
            }

            return Ok(new
            {
                StudentID = studentId,
                NeptunCode = student.NeptunCode,
                Name = student.Name,
                RiskLevel = prediction.Risk,
                Probability = Math.Round(prediction.Probability, 4),
                TopFactor1 = prediction.TopFactor1,
                TopFactor2 = prediction.TopFactor2,
                TopFactor3 = prediction.TopFactor3,
                Features = features,
                SavedToDb = saveToDb
            });
        }

        // POST api/risk/predict-all
        [HttpPost("predict-all")]
        public async Task<IActionResult> PredictAll([FromQuery] bool saveToDb = true)
        {
            if (!_riskService.IsTrained)
                return BadRequest("Model not trained. Call POST /api/risk/train first.");

            var students = await _db.Students
                .Include(s => s.Enrollments)
                    .ThenInclude(e => e.Course)
                .Include(s => s.GPASummaries)
                .Where(s => s.IsActive)
                .ToListAsync();

            int targetSemester = await GetLatestSemesterIdAsync();
            var results = new List<object>();

            foreach (var student in students)
            {
                // Skip students with no graded enrollments — don't predict or save
                bool hasData = student.Enrollments?
                    .Any(e => e.GradePoint.HasValue && e.Course != null) ?? false;

                if (!hasData)
                {
                    results.Add(new
                    {
                        StudentID = student.StudentID,
                        NeptunCode = student.NeptunCode,
                        Name = student.Name,
                        RiskLevel = "No Data",
                        Probability = 0.0,
                        TopFactor1 = "No graded enrollments"
                    });
                    continue; // skip saveToDb for these
                }

                var features = BuildFeatures(student);
                var prediction = _riskService.Predict(features);

                results.Add(new
                {
                    StudentID = student.StudentID,
                    NeptunCode = student.NeptunCode,
                    Name = student.Name,
                    RiskLevel = prediction.Risk,
                    Probability = Math.Round(prediction.Probability, 4),
                    TopFactor1 = prediction.TopFactor1
                });

                if (saveToDb)
                {
                    var record = new RiskPrediction
                    {
                        StudentID = student.StudentID,
                        SemesterID = targetSemester,
                        RiskLevel = prediction.Risk,
                        RiskScore = (decimal)prediction.Probability,
                        TopFactor1 = prediction.TopFactor1,
                        TopFactor2 = prediction.TopFactor2,
                        TopFactor3 = prediction.TopFactor3,
                        ModelVersion = "v1.0",
                        PredictedAt = DateTime.Now
                    };
                    _db.RiskPredictions.Add(record);
                }
            }

            if (saveToDb)
                await _db.SaveChangesAsync();

            return Ok(new
            {
                TotalProcessed = results.Count,
                HighRisk = results.Count(r => ((dynamic)r).RiskLevel == "High"),
                MediumRisk = results.Count(r => ((dynamic)r).RiskLevel == "Medium"),
                LowRisk = results.Count(r => ((dynamic)r).RiskLevel == "Low"),
                NoData = results.Count(r => ((dynamic)r).RiskLevel == "No Data"),
                SavedToDb = saveToDb,
                Students = results
            });
        }

        // GET api/risk/history/{studentId}
        [HttpGet("history/{studentId}")]
        public async Task<IActionResult> GetHistory(int studentId)
        {
            var history = await _db.RiskPredictions
                .Include(r => r.Semester)
                .Where(r => r.StudentID == studentId)
                .OrderByDescending(r => r.PredictedAt)
                .Select(r => new
                {
                    r.PredictionID,
                    r.RiskLevel,
                    RiskScore = Math.Round((double)r.RiskScore, 4),
                    SemesterName = r.Semester != null ? r.Semester.Name : "Unknown",
                    r.TopFactor1,
                    r.TopFactor2,
                    r.TopFactor3,
                    r.ModelVersion,
                    r.PredictedAt
                })
                .ToListAsync();

            return Ok(history);
        }

        // --------------------------------------------------------
        // Helpers
        // --------------------------------------------------------
        private static StudentFeatures BuildFeatures(Student student)
        {
            var graded = student.Enrollments
                ?.Where(e => e.GradePoint.HasValue && e.Course != null)
                .ToList() ?? new();

            float gpa = 0f;
            if (graded.Any())
            {
                double pts = graded.Sum(e => (double)e.GradePoint!.Value * e.Course!.Credits);
                double cr = graded.Sum(e => (double)e.Course!.Credits);
                gpa = cr > 0 ? (float)(pts / cr) : 0f;
            }

            float attendance = student.Enrollments?
                .Where(e => e.AttendanceRate.HasValue)
                .Select(e => (float)e.AttendanceRate!.Value)
                .DefaultIfEmpty(0f)
                .Average() ?? 0f;

            float failed = graded.Count(e => e.GradePoint == 1);
            float credits = graded.Where(e => e.GradePoint >= 2).Sum(e => e.Course!.Credits);

            float trend = 0f;
            if (student.GPASummaries != null && student.GPASummaries.Count >= 2)
            {
                var sorted = student.GPASummaries.OrderBy(g => g.SemesterID).ToList();
                trend = (float)((double)sorted.Last().WeightedGPA
                               - (double)sorted.First().WeightedGPA);
            }

            return new StudentFeatures
            {
                GPA = gpa,
                AttendanceRate = attendance,
                CoursesTaken = graded.Count,
                CoursesFailed = failed,
                CreditsEarned = credits,
                GPATrend = trend
            };
        }

        private async Task<int> GetLatestSemesterIdAsync()
        {
            var latest = await _db.Semesters
                .OrderByDescending(s => s.StartDate)
                .FirstOrDefaultAsync();
            return latest?.SemesterID ?? 1;
        }
    }
}