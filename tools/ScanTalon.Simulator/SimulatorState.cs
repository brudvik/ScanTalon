using System.Collections.Concurrent;

namespace ScanTalon.Simulator;

/// <summary>What a request to the simulator should be answered with.</summary>
/// <param name="Status">The HTTP status code.</param>
/// <param name="Body">The page (JPEG) for a 200 to NextDocument; otherwise null.</param>
/// <param name="Location">The job's address for a 201 to ScanJobs; otherwise null.</param>
public sealed record SimulatorAnswer(int Status, byte[]? Body = null, string? Location = null);

/// <summary>
/// The simulated scanner's jobs and their pages: creating jobs, handing out pages one by one with the
/// profile's quirks, and ending jobs. Thread safe, since HTTP requests arrive in parallel.
/// </summary>
/// <param name="profile">How the scanner behaves.</param>
public sealed class SimulatorState(SimulatorProfile profile)
{
    private readonly object _lock = new();
    private readonly Dictionary<int, Job> _jobs = [];
    private int _nextJobId = 1;
    private int _busyPollsLeft;

    /// <summary>A job in progress.</summary>
    private sealed class Job(int id, JobSettings settings, int pageCount)
    {
        public int Id { get; } = id;
        public JobSettings Settings { get; } = settings;
        public int PageCount { get; } = pageCount;
        public int Delivered { get; set; }
        public int NotReadyLeft { get; set; }
        public bool Ended { get; set; }
    }

    /// <summary>Every request the simulator answered, as "METHOD /path STATUS", for the tests.</summary>
    public ConcurrentQueue<string> Log { get; } = new();

    /// <summary>The settings of every job created, in order.</summary>
    public ConcurrentQueue<JobSettings> Jobs { get; } = new();

    /// <summary>The pages delivered, as "job/page", e.g. "1/3", in order.</summary>
    public ConcurrentQueue<string> Delivered { get; } = new();

    /// <summary>True while a job is running (the status then says "Processing").</summary>
    public bool IsProcessing
    {
        get { lock (_lock) return _jobs.Values.Any(j => !j.Ended); }
    }

    /// <summary>Whether the feeder has paper, for the status.</summary>
    public bool FeederLoaded => profile.FeederSheets > 0;

    /// <summary>Creates a job (<c>POST ScanJobs</c>).</summary>
    /// <param name="settings">The parsed ScanSettings; null when the body could not be read.</param>
    /// <param name="baseUri">The scanner's eSCL root, e.g. <c>http://127.0.0.1:8090/eSCL/</c>.</param>
    public SimulatorAnswer CreateJob(JobSettings? settings, Uri baseUri)
    {
        lock (_lock)
        {
            if (_busyPollsLeft > 0)
            {
                _busyPollsLeft--;
                return new SimulatorAnswer(503);
            }
            if (settings is null) return new SimulatorAnswer(400);
            if (_jobs.Values.Any(j => !j.Ended)) return new SimulatorAnswer(503);
            if (profile.StrictSettings && !Acceptable(settings)) return new SimulatorAnswer(400);

            var feeder = settings.Source == "Feeder";
            var pages = feeder ? profile.FeederSheets * (settings.Duplex ? 2 : 1) : 1;
            var job = new Job(_nextJobId++, settings, pages) { NotReadyLeft = profile.NotReadyPolls };
            _jobs[job.Id] = job;
            Jobs.Enqueue(settings);

            var path = $"{baseUri.AbsolutePath}ScanJobs/{job.Id}" + (profile.LocationTrailingSlash ? "/" : "");
            var location = profile.RelativeLocation ? path : new Uri(baseUri, path).ToString();
            return new SimulatorAnswer(201, Location: location);
        }
    }

    /// <summary>The next page of a job (<c>GET ScanJobs/{id}/NextDocument</c>).</summary>
    /// <param name="id">The job number from the address.</param>
    public SimulatorAnswer NextDocument(int id)
    {
        int page;
        Job job;
        lock (_lock)
        {
            if (!_jobs.TryGetValue(id, out job!) || job.Ended) return new SimulatorAnswer(404);

            if (profile.JamAfterPage > 0 && job.Delivered == profile.JamAfterPage && job.Settings.Source == "Feeder")
            {
                End(job);
                return new SimulatorAnswer(409);
            }
            if (job.Delivered >= job.PageCount)
            {
                // The quirk: the glass job stays open and never says it is done.
                if (job.Settings.Source == "Platen" && profile.PlatenJobNeverEnds) return new SimulatorAnswer(503);
                End(job);
                return new SimulatorAnswer(profile.GoneAtEnd ? 410 : 404);
            }
            if (job.NotReadyLeft > 0)
            {
                job.NotReadyLeft--;
                return new SimulatorAnswer(503);
            }
            page = ++job.Delivered;
            job.NotReadyLeft = profile.NotReadyPolls;
        }

        // Render outside the lock: a 600 dpi page takes a moment.
        var image = PageRenderer.Render(job.Settings, page, profile.Photos);
        Delivered.Enqueue($"{id}/{page}");
        return new SimulatorAnswer(200, image);
    }

    /// <summary>Ends a job (<c>DELETE ScanJobs/{id}</c>).</summary>
    /// <param name="id">The job number from the address.</param>
    public SimulatorAnswer Delete(int id)
    {
        lock (_lock)
        {
            if (!_jobs.TryGetValue(id, out var job)) return new SimulatorAnswer(404);
            if (!job.Ended) End(job);
            return new SimulatorAnswer(200);
        }
    }

    /// <summary>Marks the job as done and, for the matching quirk, makes the next few new jobs wait.</summary>
    private void End(Job job)
    {
        job.Ended = true;
        _busyPollsLeft = profile.BusyAfterJobPolls;
    }

    /// <summary>Whether the scanner has the source, colour mode and resolution asked for.</summary>
    private bool Acceptable(JobSettings settings)
    {
        var source = settings.Source switch
        {
            "Platen" => profile.HasPlaten,
            "Feeder" => profile.HasFeeder && (!settings.Duplex || profile.DuplexFeeder),
            _ => false
        };
        var resolution = profile.ResolutionRange
            ? settings.Resolution >= SimulatorXml.Resolutions[0] && settings.Resolution <= SimulatorXml.Resolutions[^1]
            : SimulatorXml.Resolutions.Contains(settings.Resolution);
        return source && resolution && settings.ColorMode is "RGB24" or "Grayscale8";
    }
}
