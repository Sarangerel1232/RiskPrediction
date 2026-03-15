# StudentRISK — File Changes Guide

## What Changed From Your Old Code

### OLD schema problem
Your old code used `e.Grade` and `e.Attendance` (flat numbers).
The new DB uses `e.GradePoint` (1-5 BME scale) and `e.AttendanceRate` (0-100%).

---

## New Project Structure

```
StudentRISK/
│
├── Models/
│   ├── Entities.cs          ← ALL entity classes (Student, Course, Enrollment, etc.)
│   └── AppDbContext.cs      ← EF Core DbContext with relationships
│
├── Controllers/
│   ├── StudentController.cs ← Analytics endpoints
│   └── RiskController.cs    ← ML training + prediction endpoints
│
├── BusinessLogic/
│   ├── AnalyticsService.cs  ← GPA calc, student profile, search, DTOs
│   └── RiskPredictionService.cs ← ML.NET model + evaluation
│
└── Program.cs               ← Startup + auto-train on launch
```

---

## API Endpoints

### Student Analytics
| Method | URL | Description |
|--------|-----|-------------|
| GET | `/api/student/search?q=Kovács` | Search by name or Neptun code |
| GET | `/api/student/{id}/profile` | Full profile with GPA trend + risk |
| GET | `/api/student/{id}/gpa-trend` | Semester-by-semester GPA history |
| GET | `/api/student/{id}/cumulative-gpa` | Overall credit-weighted GPA |
| GET | `/api/student/departments` | Department overview with avg GPA |

### Risk Prediction
| Method | URL | Description |
|--------|-----|-------------|
| POST | `/api/risk/train` | Train ML model on DB data |
| GET  | `/api/risk/evaluation` | Accuracy + confusion matrix |
| POST | `/api/risk/predict/{id}?saveToDb=true` | Predict for one student |
| POST | `/api/risk/predict-all?saveToDb=true` | Predict for all active students |
| GET  | `/api/risk/history/{id}` | Past predictions for a student |

---

## Correct Workflow

1. Run the SQL script → DB is populated
2. Start the API → ML model trains automatically on startup
3. Swagger opens at `http://localhost:5000`
4. Test: `GET /api/student/1/profile`
5. Test: `POST /api/risk/predict/5?saveToDb=true` (high-risk student)
6. Test: `GET /api/risk/evaluation` → see confusion matrix + accuracy

---

## Key Fixes From Old Code

| Issue | Old Code | New Code |
|-------|----------|----------|
| Grade field | `e.Grade` | `e.GradePoint` (1-5 scale) |
| Attendance field | `e.Attendance` | `e.AttendanceRate` (0-100%) |
| Course.SemesterID | Used (wrong) | Removed — SemesterID is in Enrollment |
| Model trained per request | In constructor | Singleton + background startup |
| Training features | 3 features | 6 features (GPA, Attendance, CoursesFailed, CreditsEarned, GPATrend, CoursesTaken) |
| Risk label logic | Only GPA | Multi-factor (GPA + Attendance + Failures + Trend) |
| No evaluation output | Missing | MacroAccuracy, MicroAccuracy, LogLoss, ConfusionMatrix |
| No save to DB | Missing | `saveToDb=true` param saves to RiskPredictions table |
| No human factors | Missing | TopFactor1/2/3 auto-generated from features |

---

## NuGet Packages Required

```xml
<PackageReference Include="Microsoft.EntityFrameworkCore.SqlServer" Version="8.*" />
<PackageReference Include="Microsoft.EntityFrameworkCore.Tools" Version="8.*" />
<PackageReference Include="Microsoft.ML" Version="3.*" />
<PackageReference Include="Swashbuckle.AspNetCore" Version="6.*" />
```
