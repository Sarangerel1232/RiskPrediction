// ============================================================
//  Controllers/StudentController.cs
// ============================================================

using Microsoft.AspNetCore.Mvc;
using StudentRISK.BusinessLogic;

namespace StudentRISK.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class StudentController : ControllerBase
    {
        private readonly AnalyticsService _analytics;

        public StudentController(AnalyticsService analytics)
        {
            _analytics = analytics;
        }

        // GET api/student/search?q=Kovács
        [HttpGet("search")]
        public async Task<IActionResult> Search([FromQuery] string q)
        {
            if (string.IsNullOrWhiteSpace(q))
                return BadRequest("Query parameter 'q' is required.");

            var results = await _analytics.SearchStudents(q);
            return Ok(results);
        }

        // GET api/student/{id}/profile
        [HttpGet("{id}/profile")]
        public async Task<IActionResult> GetProfile(int id)
        {
            var profile = await _analytics.GetStudentProfile(id);
            if (profile == null)
                return NotFound($"Student with ID {id} not found.");
            return Ok(profile);
        }

        // GET api/student/{id}/gpa-trend
        [HttpGet("{id}/gpa-trend")]
        public async Task<IActionResult> GetGPATrend(int id)
        {
            var trend = await _analytics.GetGPATrend(id);
            return Ok(trend);
        }

        // GET api/student/{id}/cumulative-gpa
        [HttpGet("{id}/cumulative-gpa")]
        public async Task<IActionResult> GetCumulativeGPA(int id)
        {
            var gpa = await _analytics.CalculateCumulativeGPA(id);
            return Ok(new { StudentID = id, CumulativeGPA = gpa });
        }

        // GET api/student/departments
        [HttpGet("departments")]
        public async Task<IActionResult> GetDepartmentSummaries()
        {
            var summaries = await _analytics.GetDepartmentSummaries();
            return Ok(summaries);
        }
    }
}
