using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace RagDemo;

public static class Program
{
	public static async Task Main(string[] args)
	{
		var configuration = new ConfigurationBuilder()
			.SetBasePath(AppContext.BaseDirectory)
			.AddJsonFile("appsettings.json", optional: false, reloadOnChange: false)
			.AddEnvironmentVariables(prefix: "RAGDEMO__")
			.Build();

		using var loggerFactory = LoggerFactory.Create(builder =>
		{
			builder
				.AddSimpleConsole(options =>
				{
					options.TimestampFormat = "HH:mm:ss ";
					options.SingleLine = true;
				})
				.SetMinimumLevel(LogLevel.Information);
		});

		var settings = AppSettings.Load(configuration);
		var logger = loggerFactory.CreateLogger("RagDemo");

		using var httpClient = new HttpClient { Timeout = TimeSpan.FromSeconds(120) };

		var ollamaClient = new OllamaClient(settings, httpClient, loggerFactory.CreateLogger<OllamaClient>());
		var qdrantClient = new QdrantClient(settings, httpClient, loggerFactory.CreateLogger<QdrantClient>());
		var workflow = new RagWorkflow(settings, ollamaClient, qdrantClient, loggerFactory.CreateLogger<RagWorkflow>());

		if (args.Length == 0)
		{
			PrintUsage();
			return;
		}

		switch (args[0].ToLowerInvariant())
		{
			case "ingest":
				await workflow.IngestApplicantProfileAsync();
				break;
			case "match":
				var jobDescription = args.Length > 1
					? string.Join(' ', args.Skip(1))
					: ReadJobDescriptionFromConsole();

				if (string.IsNullOrWhiteSpace(jobDescription))
				{
					logger.LogWarning("No job description provided.");
					return;
				}

				var result = await workflow.MatchApplicantToJobAsync(jobDescription);
				Console.WriteLine(result);
				break;
			case "interactive":
				await RunInteractiveLoop(workflow);
				break;
			default:
				PrintUsage();
				break;
		}
	}

	private static async Task RunInteractiveLoop(RagWorkflow workflow)
	{
		Console.WriteLine("Applicant matching mode. Paste a job description and press Enter.");
		Console.WriteLine("Type 'exit' to quit.");

		while (true)
		{
			Console.Write("\njob> ");
			var input = Console.ReadLine();

			if (string.Equals(input, "exit", StringComparison.OrdinalIgnoreCase))
			{
				break;
			}

			if (string.IsNullOrWhiteSpace(input))
			{
				continue;
			}

			var result = await workflow.MatchApplicantToJobAsync(input);
			Console.WriteLine();
			Console.WriteLine(result);
		}
	}

	private static string ReadJobDescriptionFromConsole()
	{
		Console.WriteLine("Paste the job description. End with an empty line:");
		var lines = new List<string>();

		while (true)
		{
			var line = Console.ReadLine();
			if (string.IsNullOrWhiteSpace(line))
			{
				break;
			}

			lines.Add(line);
		}

		return string.Join(Environment.NewLine, lines);
	}

	private static void PrintUsage()
	{
		Console.WriteLine("RAG Applicant Demo");
		Console.WriteLine("Usage:");
		Console.WriteLine("  dotnet run -- ingest");
		Console.WriteLine("  dotnet run -- match \"<job description>\"");
		Console.WriteLine("  dotnet run -- interactive");
		Console.WriteLine();
		Console.WriteLine("Environment overrides (prefix RAGDEMO__):");
		Console.WriteLine("  OLLAMABASEURL, QDRANTBASEURL, CHATMODEL, EMBEDDINGMODEL, COLLECTIONNAME, TOPK, MINSCORE, DATAFILEPATH");
	}
}
