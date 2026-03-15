
using Microsoft.ML;
using Microsoft.ML.Data;
using StudentRISK.DataAccess.Models;

namespace StudentRISK.BusinessLogic
{
    public class StudentRiskData
    {
        public float GPA { get; set; }
        public float AttendanceRate { get; set; }
        public float CoursesTaken { get; set; }
        public float CoursesFailed { get; set; }
        public float CreditsEarned { get; set; }
        public float GPATrend { get; set; }
        public string Label { get; set; } = "Low";
    }

    public class StudentFeatures
    {
        public float GPA { get; set; }
        public float AttendanceRate { get; set; }
        public float CoursesTaken { get; set; }
        public float CoursesFailed { get; set; }
        public float CreditsEarned { get; set; }
        public float GPATrend { get; set; }
    }

    public class StudentRiskPrediction
    {
        public string Risk { get; set; } = "";
        public float Probability { get; set; }
        public string TopFactor1 { get; set; } = "";
        public string TopFactor2 { get; set; } = "";
        public string TopFactor3 { get; set; } = "";
    }

    public class ModelEvaluationResult
    {
        public double MacroAccuracy { get; set; }
        public double MicroAccuracy { get; set; }
        public double LogLoss { get; set; }
        public string ConfusionMatrix { get; set; } = "";
        public int TrainingSamples { get; set; }
        public int TestSamples { get; set; }
        public DateTime TrainedAt { get; set; }
    }

    public class RiskPredictionService
    {
        private readonly MLContext _mlContext;
        private ITransformer? _model;
        private string[] _keyToLabel = Array.Empty<string>();

        private bool _isTrained = false;
        private ModelEvaluationResult? _lastEvaluation;

        public bool IsTrained => _isTrained;
        public ModelEvaluationResult? LastEvaluation => _lastEvaluation;

        public RiskPredictionService()
        {
            _mlContext = new MLContext(seed: 42);
        }

        // --------------------------------------------------------
        // Build training rows
        // --------------------------------------------------------
        public List<StudentRiskData> BuildTrainingData(List<Student> students)
        {
            var data = new List<StudentRiskData>();
            foreach (var s in students)
            {
                if (s.Enrollments == null || !s.Enrollments.Any()) continue;
                var graded = s.Enrollments
                    .Where(e => e.GradePoint.HasValue && e.Course != null).ToList();
                if (!graded.Any()) continue;

                double pts = graded.Sum(e => (double)e.GradePoint!.Value * e.Course!.Credits);
                double cr = graded.Sum(e => (double)e.Course!.Credits);
                float gpa = cr > 0 ? (float)(pts / cr) : 0f;

                float att = s.Enrollments
                    .Where(e => e.AttendanceRate.HasValue)
                    .Select(e => (float)e.AttendanceRate!.Value)
                    .DefaultIfEmpty(0f).Average();

                float failed = graded.Count(e => e.GradePoint == 1);
                float credits = graded.Where(e => e.GradePoint >= 2).Sum(e => e.Course!.Credits);

                float trend = 0f;
                if (s.GPASummaries?.Count >= 2)
                {
                    var sorted = s.GPASummaries.OrderBy(g => g.SemesterID).ToList();
                    trend = (float)((double)sorted.Last().WeightedGPA - (double)sorted.First().WeightedGPA);
                }

                data.Add(new StudentRiskData
                {
                    GPA = gpa,
                    AttendanceRate = att,
                    CoursesTaken = graded.Count,
                    CoursesFailed = failed,
                    CreditsEarned = credits,
                    GPATrend = trend,
                    Label = AssignRiskLabel(gpa, att, failed, trend)
                });
            }
            return data;
        }

        private static string AssignRiskLabel(float gpa, float att, float failed, float trend)
        {
            int s = 0;
            if (gpa < 2.0f) s += 3; else if (gpa < 2.5f) s += 2; else if (gpa < 3.0f) s += 1;
            if (att < 50f) s += 3; else if (att < 65f) s += 2; else if (att < 75f) s += 1;
            if (failed >= 3) s += 3; else if (failed >= 2) s += 2; else if (failed >= 1) s += 1;
            if (trend < -1.0f) s += 2; else if (trend < -0.5f) s += 1;
            return s switch { >= 6 => "High", >= 3 => "Medium", _ => "Low" };
        }

        // --------------------------------------------------------
        // Train
        // --------------------------------------------------------
        public ModelEvaluationResult Train(List<Student> students)
        {
            var allData = BuildTrainingData(students);
            if (allData.Count < 5)
                throw new InvalidOperationException($"Not enough data: {allData.Count} rows.");

            // Manual 80/20 split by index (reproducible)
            int trainCount = (int)(allData.Count * 0.8);
            var trainList = allData.Take(trainCount).ToList();
            var testList = allData.Skip(trainCount).ToList();
            if (!testList.Any()) testList = allData.Take(3).ToList(); // fallback

            var trainView = _mlContext.Data.LoadFromEnumerable(trainList);

            // Pipeline: ends at SdcaMaximumEntropy — NO MapKeyToValue
            var pipeline =
                _mlContext.Transforms.Conversion.MapValueToKey("Label")
                .Append(_mlContext.Transforms.Concatenate("Features",
                    nameof(StudentRiskData.GPA),
                    nameof(StudentRiskData.AttendanceRate),
                    nameof(StudentRiskData.CoursesTaken),
                    nameof(StudentRiskData.CoursesFailed),
                    nameof(StudentRiskData.CreditsEarned),
                    nameof(StudentRiskData.GPATrend)))
                .Append(_mlContext.Transforms.NormalizeMinMax("Features"))
                .Append(_mlContext.MulticlassClassification.Trainers
                    .SdcaMaximumEntropy("Label", "Features",
                        maximumNumberOfIterations: 100));

            _model = pipeline.Fit(trainView);

            // Extract key->label mapping from schema metadata
            var sampleView = _mlContext.Data.LoadFromEnumerable(trainList.Take(1));
            var transformed = _model.Transform(sampleView);
            var predCol = transformed.Schema["PredictedLabel"];
            var keyMeta = default(VBuffer<ReadOnlyMemory<char>>);
            predCol.GetKeyValues(ref keyMeta);
            _keyToLabel = keyMeta.DenseValues().Select(v => v.ToString()).ToArray();

            _isTrained = true;

            // --------------------------------------------------------
            // Manual evaluation — no Evaluate() call
            // --------------------------------------------------------
            var testView = _mlContext.Data.LoadFromEnumerable(testList);
            var testOutput = _model.Transform(testView);

            // Read actual labels (string) from test input
            var actualLabels = testList.Select(r => r.Label).ToArray();

            // Read predicted label keys (uint) from output, decode to string
            var predictedKeys = testOutput.GetColumn<uint>("PredictedLabel").ToArray();
            var predictedLabels = predictedKeys
                .Select(k => (k > 0 && k <= _keyToLabel.Length) ? _keyToLabel[k - 1] : "Unknown")
                .ToArray();

            // Read score vectors
            var scoreVectors = testOutput.GetColumn<float[]>("Score").ToArray();

            // Compute metrics
            string[] classes = new[] { "High", "Medium", "Low" };
            int total = actualLabels.Length;
            int correct = actualLabels.Zip(predictedLabels, (a, p) => a == p ? 1 : 0).Sum();
            double microAcc = total > 0 ? (double)correct / total : 0.0;

            // Per-class recall for macro accuracy
            double macroAcc = classes.Average(cls =>
            {
                int classTotal = actualLabels.Count(l => l == cls);
                int classCorrect = actualLabels.Zip(predictedLabels, (a, p) => a == cls && p == cls ? 1 : 0).Sum();
                return classTotal > 0 ? (double)classCorrect / classTotal : 1.0;
            });

            // Log loss
            double logLoss = 0.0;
            for (int i = 0; i < total; i++)
            {
                string actual = actualLabels[i];
                int ci = Array.IndexOf(classes, actual);
                if (ci >= 0 && i < scoreVectors.Length && ci < scoreVectors[i].Length)
                {
                    double p = Math.Max(scoreVectors[i][ci], 1e-10);
                    logLoss -= Math.Log(p);
                }
            }
            logLoss = total > 0 ? logLoss / total : 0.0;

            // Confusion matrix
            string cmText = BuildManualConfusionMatrix(actualLabels, predictedLabels, classes);

            _lastEvaluation = new ModelEvaluationResult
            {
                MacroAccuracy = Math.Round(macroAcc, 4),
                MicroAccuracy = Math.Round(microAcc, 4),
                LogLoss = Math.Round(logLoss, 4),
                ConfusionMatrix = cmText,
                TrainingSamples = trainList.Count,
                TestSamples = testList.Count,
                TrainedAt = DateTime.Now
            };

            return _lastEvaluation;
        }

        // --------------------------------------------------------
        // Predict — Transform single row, decode uint key
        // --------------------------------------------------------
        public StudentRiskPrediction Predict(StudentFeatures features)
        {
            if (!_isTrained || _model == null)
                throw new InvalidOperationException("Model not trained yet.");

            var singleRow = new List<StudentRiskData>
            {
                new StudentRiskData
                {
                    GPA            = features.GPA,
                    AttendanceRate = features.AttendanceRate,
                    CoursesTaken   = features.CoursesTaken,
                    CoursesFailed  = features.CoursesFailed,
                    CreditsEarned  = features.CreditsEarned,
                    GPATrend       = features.GPATrend,
                    Label          = "Low"
                }
            };

            var inputView = _mlContext.Data.LoadFromEnumerable(singleRow);
            var outputView = _model.Transform(inputView);

            var keyArr = outputView.GetColumn<uint>("PredictedLabel").ToArray();
            var scoreArr = outputView.GetColumn<float[]>("Score").ToArray();

            uint key = keyArr.FirstOrDefault();
            string label = (key > 0 && key <= _keyToLabel.Length)
                ? _keyToLabel[key - 1] : "Unknown";

            float probability = scoreArr.FirstOrDefault()?.Max() ?? 0f;
            var factors = BuildRiskFactors(features);

            return new StudentRiskPrediction
            {
                Risk = label,
                Probability = probability,
                TopFactor1 = factors.Count > 0 ? factors[0] : "",
                TopFactor2 = factors.Count > 1 ? factors[1] : "",
                TopFactor3 = factors.Count > 2 ? factors[2] : ""
            };
        }

        private static List<string> BuildRiskFactors(StudentFeatures f)
        {
            var factors = new List<(int w, string t)>();

            if (f.GPA < 2.0f) factors.Add((10, $"Very low GPA ({f.GPA:F2} / 5.0)"));
            else if (f.GPA < 2.5f) factors.Add((8, $"Below average GPA ({f.GPA:F2} / 5.0)"));
            else if (f.GPA < 3.0f) factors.Add((5, $"Borderline GPA ({f.GPA:F2} / 5.0)"));

            if (f.AttendanceRate < 50f) factors.Add((10, $"Critically low attendance ({f.AttendanceRate:F0}%)"));
            else if (f.AttendanceRate < 65f) factors.Add((7, $"Low attendance ({f.AttendanceRate:F0}%)"));
            else if (f.AttendanceRate < 75f) factors.Add((4, $"Below recommended attendance ({f.AttendanceRate:F0}%)"));

            if (f.CoursesFailed >= 3) factors.Add((9, $"Failed {(int)f.CoursesFailed} courses"));
            else if (f.CoursesFailed >= 2) factors.Add((6, $"Failed {(int)f.CoursesFailed} courses"));
            else if (f.CoursesFailed >= 1) factors.Add((3, "Failed 1 course this period"));

            if (f.GPATrend < -1.0f) factors.Add((8, $"Significant GPA decline ({f.GPATrend:F2} pts)"));
            else if (f.GPATrend < -0.5f) factors.Add((5, $"Declining GPA trend ({f.GPATrend:F2} pts)"));

            if (f.CreditsEarned < 10f && f.CoursesTaken > 3)
                factors.Add((6, $"Low credit completion ({(int)f.CreditsEarned} credits)"));

            return factors.OrderByDescending(x => x.w).Select(x => x.t).Take(3).ToList();
        }

        private static string BuildManualConfusionMatrix(
            string[] actual, string[] predicted, string[] classes)
        {
            var sb = new System.Text.StringBuilder();
            sb.AppendLine($"{"",10} | {"Pred High",10} {"Pred Med",10} {"Pred Low",10}");
            sb.AppendLine(new string('-', 45));

            foreach (var actualClass in classes)
            {
                sb.Append($"{"Act " + actualClass,-10} |");
                foreach (var predClass in classes)
                {
                    int count = actual.Zip(predicted, (a, p) => a == actualClass && p == predClass ? 1 : 0).Sum();
                    sb.Append($" {count,10}");
                }
                sb.AppendLine();
            }
            return sb.ToString();
        }
    }
}
