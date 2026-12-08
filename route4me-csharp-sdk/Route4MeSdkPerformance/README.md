# C# SDK offline performance harness

This console project consumes the SDK's `netstandard2.0` asset from a .NET 8 process. It uses generated inputs, temporary synthetic import files and in-memory HTTP responses. It requires no API key and makes no service calls.

The hosted offline regression workflow runs `--verify` on Windows and Linux. Verification exercises every size twice and checks response ordering, query fields, import completion and serialization semantics. It does not collect timing or allocation samples.

| Workload | Size counts |
| --- | --- |
| `request.route-read` | Legacy route destinations |
| `request.route-read-wide-retained` | Legacy route stops with a 4 KiB alias each. After the first read, the preceding decoded route stays live during the next read. Verification checks result ownership. |
| `request.route-resequence-one` and `request.route-resequence-all` | Legacy route stops, with one edited stop or every stop edited |
| `route.duplicate-id-precedence` | Stops per input route. Size 1 is a null-ID control. At sizes 32 and 256, half the stops repeat earlier IDs, including one null ID. This comparison issues no requests and runs in `--measure` and `--verify`. |
| `request.address-book-page` | V5 address book contacts in one synthetic page |
| `pagination.address-book-pages` | Consecutive V5 address book pages requested by the caller, with one distinct contact per page. Available in `--measure` and `--verify`. |
| `optimization-request-model` and `optimization-request-json` | Addresses in a route optimization request |
| `initialization.legacy-clients` and `initialization.v5-clients` | Legacy or V5 managers constructed without issuing a request |
| `validation.contact-fields-valid` and `validation.contact-fields-mixed` | Contact rows passed through the coordinate and service-time validators |
| `address-book-query` | Address book query objects built and encoded |
| `serialization.query-single-type` and `serialization.query-mixed-types` | Prebuilt caller-defined query objects with inherited properties, duplicate values and escaped text |
| `serialization.json-custom-converter` | Rows of a nested request serialized by the SDK's Newtonsoft.Json helper with a property converter |
| `bulk-contact-id-json` | Contact IDs in a V5 bulk request model |
| `import.csv-addresses` and `import.json-addresses` | Addresses read through the SDK's file import methods |
| `import.csv-boundary-wide` | CSV addresses with quoted Unicode text, duplicate rows and 31-row chunks |
| `pool.shared.serial`, `pool.shared.parallel`, `pool.distinct.serial`, `pool.distinct.parallel` | Connection pool leases acquired and released |
| `export.route-seekable` and `export.route-nonseekable` | KiB read by the V5 raw route export from an in-memory response stream |

## Controlled measurement

Use a Release build on an authorized benchmark worker. Supply the full source commit of the SDK revision used to build the DLL. Record the machine type, CPU and OS image alongside the output. Run both revisions on the same worker with the same .NET runtime, build modes, input sizes and iteration counts. Alternate the order of the two revisions between fresh processes and retain raw samples.

```text
dotnet Route4MeSdkPerformance.dll --measure request.route-read 32 100 <commit-sha>
dotnet Route4MeSdkPerformance.dll --first-request request.route-read 32 <commit-sha>
dotnet Route4MeSdkPerformance.dll --cold-start <commit-sha>
dotnet Route4MeSdkPerformance.dll --cold-start v5 <commit-sha>
```

The steady-state mode accepts sizes 1, 32 and 256 and between 1 and 10,000 iterations per sample. Each process runs four warmup batches and emits 15 raw samples with wall time, process CPU time, managed allocation bytes and GC counts. Divide batch time and allocation bytes by the recorded iteration count for per-operation values. Choose a batch large enough to resolve CPU time, and keep iteration counts identical for compared revisions.

Use multiple fresh processes for first-request and cold-start measurements. First-request samples include execution and response handling once the synthetic transport is set up. Cold-start accepts `legacy` or `v5` and defaults to `legacy`. It samples the first construction of that manager in the process and reports assemblies observed for the first time between the pre- and post-construction snapshots. Neither mode includes OS process launch. The steady-state construction workloads include loop and delegate overhead and do not issue requests. File-import measurements reuse one generated input file per process and reflect warmed filesystem caches and a zero inter-chunk pause.

Peak working set is measured for the whole process, including fixture setup and warmup. It does not establish retained managed memory or bytes copied. The in-memory transport excludes DNS, TLS and provider latency. Record host and runtime settings, sample spread and coverage limits with any result.

The pool workloads use four fixed partitions. Each partition acquires and releases leases from one shared origin or its own distinct loopback origin. Parallel mode includes scheduling overhead for up to four concurrent partitions. Samples cover lease acquisition and release from warm entries, with zero outbound requests.

The resequence workloads exercise the public legacy route comparison and update method with the same route sizes and two edit counts. Both emit one in-memory PUT and read back a complete route. Verification checks that request rows follow the original route's stop order and that the response preserves the returned stop order and values. At size 1 the two scenarios edit the same number of stops. Samples include matching, request generation and response parsing.

The route export workloads use identical byte payloads and vary whether the response stream supports seeking. `--measure` samples the full buffered export operation, including the SDK's request handling and response copy. `--verify` checks the bytes and response stream disposal.
