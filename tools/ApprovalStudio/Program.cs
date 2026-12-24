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
            foreach (var eval in report.PowerEvaluations)
            {
                var sim = report.SimulationResults.FirstOrDefault(s => s.SkillId == eval.SkillId);
                Console.WriteLine($"  - {eval.SkillId} [{eval.Grade}]: Raw={eval.RawOutputScore:F1}, Divisor={eval.ConstraintDivisor:F2}, PowerIndex={eval.EffectivePowerIndex:F2}, SimCasts={sim?.TotalCastsExecuted ?? 0}, Approved={eval.IsApproved && (sim?.Passed ?? false)}");
            }

            return report.IsApproved ? 0 : 1;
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
