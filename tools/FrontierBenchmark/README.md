# What does recording every field cost?

I compared the capture code at `9f79d1c` with the version that adds
`WrittenFields` and stores a blank flag for required text. Both versions use
the same EF Core model. The two changed files in this run were
`ChangeFrontier.cs` (Git blob `c453aca`) and `ChangeFrontierBuilder.cs`
(`fccae37`).

## Results

Single-field edits added **48–56 bytes** to the finished Frontier and less than
half a microsecond to the median capture time in these runs. The largest case,
inserting 1,000 reviews in one save, more than doubled the size of the finished
Frontier. Capture took about 16% longer and allocated about 26% more memory.
I would look at how the field buffer grows if bulk inserts became common.

Arrows show the old and new medians across three runs of 25 pairs each.
Allocated bytes include temporary objects and the result. Live bytes estimate
what the finished Frontier keeps. The paired change is the median of the 75
individual time ratios, so it can differ from dividing the two median times.
The range shows the smallest and largest paired median across the three runs.
For cases like the title edit, even the direction varied between runs.

| Save | Fields | Capture (µs) | Paired change | Run range | Allocated (B) | Live (B) | Extra live (B) |
|---|---:|---:|---:|---:|---:|---:|---:|
| Empty tracker | 0 | 1.43 → 1.54 | +6.1% | -2.7% to +11.6% | 2,064 → 2,136 | 664 → 696 | +32 |
| Title | 1 | 9.18 → 9.30 | +0.5% | -1.1% to +3.5% | 4,136 → 4,256 | 696 → 752 | +56 |
| Birth date | 1 | 5.29 → 5.70 | +6.0% | +4.8% to +11.0% | 3,072 → 3,216 | 664 → 720 | +56 |
| Synopsis (20) | 1 | 7.21 → 7.54 | +5.3% | -0.1% to +7.9% | 3,528 → 3,640 | 696 → 744 | +48 |
| Synopsis (5000) | 1 | 7.30 → 7.58 | +5.0% | -0.4% to +7.1% | 3,528 → 3,640 | 696 → 744 | +48 |
| Insert movie graph | 19 | 47.59 → 50.39 | +4.0% | +1.4% to +6.6% | 13,336 → 15,536 | 1,760 → 2,240 | +480 |
| Comment edits (1) | 1 | 7.63 → 7.89 | +4.3% | +2.8% to +6.5% | 3,616 → 3,736 | 696 → 752 | +56 |
| Review inserts (1) | 5 | 12.12 → 12.93 | +5.4% | +4.7% to +7.6% | 5,120 → 5,792 | 992 → 1,144 | +152 |
| Comment edits (100) | 100 | 471.09 → 482.77 | +2.7% | -0.4% to +6.0% | 141,256 → 150,064 | 3,864 → 6,296 | +2,432 |
| Review inserts (100) | 500 | 663.58 → 711.93 | +7.3% | +7.1% to +9.1% | 201,138 → 238,026 | 11,680 → 23,712 | +12,032 |
| Comment edits (1000) | 1,000 | 4566.75 → 4618.55 | +2.2% | +0.7% to +3.6% | 1,372,344 → 1,445,832 | 32,664 → 56,696 | +24,032 |
| Review inserts (1000) | 5,000 | 6762.25 → 8225.73 | +16.1% | +14.8% to +17.6% | 1,946,836 → 2,460,460 | 108,880 → 228,912 | +120,032 |

## What takes up the space?

On this x64 runtime, the extra live memory in the examples follows a simple rule.

```text
32 bytes per Frontier + 24 bytes per field write − 8 bytes per RequiredText
```

For example, the movie insert includes details, a budget and two age overrides.
Its 19 writes add 456 bytes. The fixed cost adds 32 bytes and the synopsis saves
8 bytes because its required-text entry shrank from 16 to 8 bytes. That comes
to **480 extra bytes**. The two synopsis edits also show why character count
matters less here. EF already holds the string, and the old Frontier shared a
reference to it. Neither version copies the whole string during capture.

## Run it

From the repository root with PowerShell, Git history including `9f79d1c`,
and an SDK that can target .NET 10, run

```powershell
./tools/FrontierBenchmark/Run.ps1
```

The script reads the baseline with `git show` and the current files from disk.
It gives each version its own namespace under `obj/capture` and compiles them
into the same Release executable. Use the script after source changes so both
copies are refreshed. Each run writes the individual timing pairs and allocation
samples to `bin/results.csv`. The two live-byte estimates repeat for every pair
in a case.

## Scope and method

- The run used .NET 10.0.16 on Windows x64, EF Core SQL Server 10.0.15,
  workstation GC and tiered compilation disabled.
- Stage each case once and let EF detect the changes. Both versions repeatedly
  call `CaptureChanges()` on that tracker with automatic change detection enabled.
  The timed work includes scanning entries and building the result. It excludes
  staging, validation, database access and HTTP. The birth date case measures
  the cost of making a previously unreported edit visible.
- Warm up both paths and double the batch size until each takes at least 25 ms.
  Alternate which version runs first for 25 paired batches. Measure elapsed
  time with `Stopwatch` and managed allocations on the calling thread with
  `GC.GetAllocatedBytesForCurrentThread()`. Divide by captures per batch.
- Estimate live bytes separately by keeping many finished Frontiers in a
  preallocated array. Measure the change in managed heap size excluding
  fragmentation across compacting collections, divide by the number of copies
  and take the median of three estimates. The tracker and source values stay
  alive throughout. Temporary builder buffers and generated-key handles count
  toward allocations only.
