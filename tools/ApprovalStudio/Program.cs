using Slopia.Content;

namespace ApprovalStudio;

public static class Program
{
    public static int Main(string[] args)
    {
        if (args.Length == 0 || args[0].Equals("validate", StringComparison.OrdinalIgnoreCase))
        {
            var dataDir = args.Length >= 2 ? args[1] : ResolveDefaultDataDir();
            var payload = ContentBundleCompiler.ReadDirectoryPayload(dataDir);
            var report = ApprovalPipeline.AuditPayload(payload);

            Console.WriteLine($"[ApprovalStudio] SchemaErrors={report.SchemaErrors.Count} | IpLeaks={report.IpLeaks.Count} | SkillsAudited={report.PowerEvaluations.Count} | Simulated={report.SimulationResults.Count(s => s.Passed)}/{report.SimulationResults.Count} | Approved={report.IsApproved}");
            foreach (var err in report.SchemaErrors)
                Console.WriteLine($"  [SCHEMA:{err.Category}] {err.ItemId}: {err.Message}");
            foreach (var leak in report.IpLeaks)
                Console.WriteLine($"  [IP_LEAK] {leak.Location}: '{leak.MatchedTerm}'");
            foreach (var eval in report.PowerEvaluations)
            {
                var sim = report.SimulationResults.FirstOrDefault(s => s.SkillId == eval.SkillId);
                if (!eval.IsApproved || !(sim?.Passed ?? false))
                {
                    Console.WriteLine($"  [FAIL] {eval.SkillId} [{eval.Grade}]: Raw={eval.RawOutputScore:F1}, Div={eval.ConstraintDivisor:F2}, PI={eval.EffectivePowerIndex:F2}, Constraints={eval.ActiveConstraintCount} | {string.Join("; ", eval.Violations)} | Sim={sim?.FailureReason}");
                }
            }

            return report.IsApproved ? 0 : 1;
        }

        if (args[0].Equals("calibrate", StringComparison.OrdinalIgnoreCase) && args.Length >= 3)
        {
            var dataDir = args[1];
            var skillFile = Path.GetFullPath(args[2]);
            var payload = ContentBundleCompiler.ReadDirectoryPayload(dataDir);
            var bands = payload.GradeBands.ToDictionary(b => b.Grade);
            var masks = payload.TileMasks.ToDictionary(m => m.Id, StringComparer.Ordinal);
            var prettyOpts = new System.Text.Json.JsonSerializerOptions(ContentBundleCompiler.JsonOptions) { WriteIndented = true };

            var skills = System.Text.Json.JsonSerializer.Deserialize<List<SpatialSkillDefinition>>(
                File.ReadAllText(skillFile, System.Text.Encoding.UTF8), ContentBundleCompiler.JsonOptions)!;

            var calibrated = new List<SpatialSkillDefinition>(skills.Count);
            double[] potSteps = [0.4, 0.7, 1.0, 1.4, 1.9, 2.6, 3.5, 4.8, 6.5, 8.8, 12.0, 16.5, 22.0, 30.0, 40.0, 54.0, 72.0, 95.0];
            int[] cdSteps = [1800, 2800, 4200, 6500, 10000, 16000, 24000, 36000];

            foreach (var sk in skills)
            {
                var band = bands[sk.Grade];
                var mask = sk.TileMaskId is not null && masks.TryGetValue(sk.TileMaskId, out var mk) ? mk : null;
                var targetMid = (band.MinPowerIndex + band.MaxPowerIndex) * 0.52;

                SpatialSkillDefinition? best = null;
                var bestDist = double.MaxValue;

                foreach (var cd in cdSteps)
                {
                    foreach (var pot in potSteps)
                    {
                        var baseOp = sk.Effects[0] with { PotencyMultiplier = pot };
                        var cand = sk with { CooldownMs = cd, Effects = [baseOp, .. sk.Effects.Skip(1)] };
                        var eval = Slopia.Simulation.PowerIndexCalculator.Evaluate(cand, band, mask);
                        if (eval.IsApproved && Slopia.Simulation.HeadlessCombatSimulator.SimulateSkill(cand, masks).Passed)
                        {
                            var dist = Math.Abs(eval.EffectivePowerIndex - targetMid);
                            if (dist < bestDist)
                            {
                                bestDist = dist;
                                best = cand;
                            }
                        }
                    }
                }

                calibrated.Add(best ?? sk);
            }

            File.WriteAllText(skillFile, System.Text.Json.JsonSerializer.Serialize(calibrated, prettyOpts), new System.Text.UTF8Encoding(false));
            Console.WriteLine($"[ApprovalStudio] Calibrados {calibrated.Count} skills em {skillFile} preservando 100% das ComposablePieces.");
            return 0;
        }

        if (args[0].Equals("generate-hxh-jjk", StringComparison.OrdinalIgnoreCase))
        {
            var repoRoot = args.Length >= 2 ? Path.GetFullPath(args[1]) : Directory.GetCurrentDirectory();
            return HxHAndJjkCatalogAuthor.GenerateValidateAndSaveAll(repoRoot);
        }

        if (args[0].Equals("pack", StringComparison.OrdinalIgnoreCase) && args.Length >= 3)
        {
            var payload = ContentBundleCompiler.ReadDirectoryPayload(args[1]);
            var (pakBytes, sha256, _) = ApprovalPipeline.ApproveAndCompile(payload);
            var outPath = Path.GetFullPath(args[2]);
            Directory.CreateDirectory(Path.GetDirectoryName(outPath)!);
            File.WriteAllBytes(outPath, pakBytes);
            Console.WriteLine($"[ApprovalStudio] Bundle compilado com sucesso: {outPath} ({pakBytes.Length} bytes | SHA256={sha256})");
            return 0;
        }

        Console.Error.WriteLine("Uso: ApprovalStudio [validate <dataDir>] | [pack <dataDir> <outPakPath>]");
        return 2;
    }

    private static string ResolveDefaultDataDir()
    {
        var dir = new DirectoryInfo(Directory.GetCurrentDirectory());
        for (var i = 0; i < 6 && dir is not null; i++, dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, "data");
            if (Directory.Exists(candidate))
                return candidate;
        }
        return "data";
    }
}
