using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Text;
using Microsoft.Xrm.Sdk;
using Newtonsoft.Json;

namespace AIObservability.TelemetryPlugin
{
    /*
     * ---------------------------------------------------------------------------------------------
     * PUBLIC SAMPLE DISCLAIMER (READ THIS BEFORE USING)
     * ---------------------------------------------------------------------------------------------
     * This repository/code is provided as a REFERENCE IMPLEMENTATION / SAMPLE for educational and
     * demonstration purposes only.
     *
     * - No warranty. This is not an officially supported Microsoft sample unless explicitly stated
     *   elsewhere in this repository.
     * - Use at your own risk. You are responsible for reviewing security, privacy, compliance, and
     *   performance requirements before using this code in any environment.
     *
     * IMPORTANT PRIVACY NOTE:
     * This sample shows how to attach contextual properties to telemetry, including fields that may
     * contain PERSONAL DATA (e.g., UserEmail) and potentially sensitive content (Prompt/Response).
     * In real deployments, you should:
     *   - Minimize or remove PII from telemetry
     *   - Avoid sending raw prompt/response text unless you have an approved business need
     *   - Consider hashing/anonymizing identifiers (e.g., user email)
     *   - Apply retention controls, access controls, and data classification policies
     *
     * IMPORTANT DATAVERSE PLUG-IN NOTE:
     * Dataverse plug-ins run with strict execution constraints (sandbox isolation, time budgets, etc.).
     * Synchronous outbound HTTP can add latency or fail due to platform/network constraints. This
     * sample is "best effort" and intentionally swallows telemetry exceptions so it won't block the
     * business transaction.
     * ---------------------------------------------------------------------------------------------
     */

    /// <summary>
    /// SAMPLE plug-in:
    /// - Runs on Create of an entity (in this sample: rks_aiactivity) in PostOperation.
    /// - Demonstrates how to send custom telemetry to Azure Application Insights using a connection
    ///   string stored in the plug-in step's Secure Configuration.
    ///
    /// NOTE:
    /// - This class is intentionally written as a "single-file sample" for readability.
    /// - For production, consider separating concerns (telemetry client, mappers, config, etc.).
    /// - Avoid sending PII or sensitive data unless approved by your organization's policies.
    /// </summary>
    public class AiActivityPlugin : IPlugin
    {
        /// <summary>
        /// Application Insights connection string (expected to be in Secure Configuration).
        /// SECURITY:
        /// - Do NOT hardcode secrets in source code.
        /// - Use Dataverse Plug-in Registration Tool Secure Configuration or a secret store pattern.
        /// </summary>
        private readonly string _connectionString;

        // Default constructor (required by Dataverse)
        public AiActivityPlugin() { }

        /// <summary>
        /// Constructor used when Secure/Unsecure config is configured on the step.
        /// - secureConfig: should contain the Application Insights connection string.
        /// - unsecureConfig: optional (can be used for non-secret settings like feature flags).
        /// </summary>
        public AiActivityPlugin(string unsecureConfig, string secureConfig)
        {
            _connectionString = secureConfig?.Trim() ?? string.Empty;
        }

        public void Execute(IServiceProvider serviceProvider)
        {
            var tracing = (ITracingService)serviceProvider.GetService(typeof(ITracingService));
            var context = (IPluginExecutionContext)serviceProvider.GetService(typeof(IPluginExecutionContext));

            tracing.Trace("AiActivityPlugin: Plugin started.");

            // If no connection string was passed in secure config, skip telemetry.
            // This makes the plug-in safe to deploy in environments where telemetry is not desired.
            if (string.IsNullOrWhiteSpace(_connectionString))
            {
                tracing.Trace("AiActivityPlugin: Secure config missing — skipping telemetry.");
                return;
            }

            try
            {
                // Basic target validation. If Target is missing or not an Entity, exit gracefully.
                if (!context.InputParameters.TryGetValue("Target", out var targetObj) ||
                    !(targetObj is Entity entity))
                {
                    tracing.Trace("AiActivityPlugin: No valid Target — exiting.");
                    return;
                }

                // This sample expects a specific entity name. For a general template repo,
                // you could change this to your demo entity OR make it configurable via unsecureConfig.
                if (!string.Equals(entity.LogicalName, "rks_aiactivity", StringComparison.OrdinalIgnoreCase))
                {
                    tracing.Trace($"AiActivityPlugin: Unexpected logical name {entity.LogicalName} — exiting.");
                    return;
                }

                // ---------------------------------------------------------------------------------
                // DATA EXTRACTION (SAMPLE)
                // ---------------------------------------------------------------------------------
                // WARNING: Some fields may be sensitive. In production:
                // - Avoid transmitting raw prompt/response.
                // - Consider removing UserEmail or hashing it.
                // - Consider using a strict allow-list of telemetry properties.
                // ---------------------------------------------------------------------------------

                var activityId = context.PrimaryEntityId;
                var name = entity.GetAttributeValue<string>("rks_name") ?? "Dataverse Interaction";

                var sessionId = entity.GetAttributeValue<string>("rks_sessionid") ?? "NotSet";
                var appTypeValue = entity.GetAttributeValue<OptionSetValue>("rks_apptype")?.Value ?? -1;

                // PII WARNING: UserEmail is personal data.
                // Consider hashing/anonymizing (e.g., SHA256) or dropping it entirely.
                var userEmail = entity.GetAttributeValue<string>("rks_useremail") ?? "NotSet";

                // SENSITIVE CONTENT WARNING:
                // Prompt/response text may contain secrets or regulated data. Consider excluding.
                var prompt = entity.GetAttributeValue<string>("rks_prompt") ?? string.Empty;
                var response = entity.GetAttributeValue<string>("rks_responsesummary") ?? string.Empty;

                var modelUsed = entity.GetAttributeValue<string>("rks_modelused") ?? "NotSet";
                var latencyMs = entity.GetAttributeValue<int?>("rks_latency") ?? 0;
                var tokensIn = entity.GetAttributeValue<int?>("rks_tokensin") ?? 0;
                var tokensOut = entity.GetAttributeValue<int?>("rks_tokensout") ?? 0;
                var success = entity.GetAttributeValue<bool?>("rks_success") ?? false;

                // Prefer OperationId for correlation in Application Insights.
                // Keep CorrelationId as a dimension for cross-checking.
                var operationId = context.OperationId != Guid.Empty
                    ? context.OperationId.ToString()
                    : context.CorrelationId.ToString();

                // ---------------------------------------------------------------------------------
                // PROPERTY BAG FOR TELEMETRY
                // ---------------------------------------------------------------------------------
                // Guidance:
                // - Keep property values small (limits apply in App Insights).
                // - Avoid high-cardinality fields when possible (cost/perf implications).
                // - Avoid sending secrets or sensitive information.
                // ---------------------------------------------------------------------------------

                var props = new Dictionary<string, string>
                {
                    ["AppArea"] = "DataversePluginSample",
                    ["EventName"] = "EntityCreated",

                    ["EntityLogicalName"] = entity.LogicalName,
                    ["EntityId"] = activityId.ToString(),
                    ["Name"] = name,

                    // Business context (optional)
                    ["SessionId"] = sessionId,
                    ["AppTypeValue"] = appTypeValue.ToString(),

                    // PII WARNING: consider removing or hashing
                    ["UserEmail"] = userEmail,

                    // SENSITIVE CONTENT WARNING: keep disabled or heavily truncated in production
                    ["ModelUsed"] = modelUsed,
                    ["Prompt"] = Truncate(prompt, 500),
                    ["Response"] = Truncate(response, 500),

                    // Performance & outcome signals
                    ["LatencyMs"] = latencyMs.ToString(),
                    ["TokensIn"] = tokensIn.ToString(),
                    ["TokensOut"] = tokensOut.ToString(),
                    ["Success"] = success ? "true" : "false",

                    // Correlation/context
                    ["CorrelationId"] = context.CorrelationId.ToString(),
                    ["OperationId"] = operationId,
                    ["OrgName"] = context.OrganizationName,
                    ["MessageName"] = context.MessageName
                };

                // ---------------------------------------------------------------------------------
                // SEND TELEMETRY (BEST EFFORT)
                // ---------------------------------------------------------------------------------
                // NOTE on Dataverse plug-ins:
                // - Synchronous HTTP calls can add latency and risk timeouts.
                // - This sample uses a short timeout and swallows errors so it will not block the
                //   business transaction.
                // - For production, consider queuing telemetry (Service Bus / Event Hub) or using an
                //   async pattern instead of direct ingestion.
                // ---------------------------------------------------------------------------------

                var client = SimpleTelemetryClient.GetClient(_connectionString);

                client.TrackTrace(
                    name: "DataversePlugin.Trace",
                    message: $"Entity created: {entity.LogicalName} ({name})",
                    properties: props);

                client.TrackEvent(
                    name: "DataversePlugin.EntityCreated",
                    properties: props);

                tracing.Trace("AiActivityPlugin: Telemetry sent successfully (best effort).");
            }
            catch (Exception ex)
            {
                // DO NOT throw:
                // Telemetry should never block the Dataverse transaction.
                tracing.Trace($"AiActivityPlugin: Telemetry error: {ex.Message}");
            }
        }

        /// <summary>
        /// Helper to cap payload size.
        /// In public demos, truncation also helps reduce risk of leaking sensitive content.
        /// </summary>
        private static string Truncate(string value, int maxLength)
        {
            if (string.IsNullOrEmpty(value)) return value;
            return value.Length <= maxLength ? value : value.Substring(0, maxLength);
        }
    }

    /// <summary>
    /// Lightweight telemetry sender that posts directly to the Application Insights ingestion endpoint (v2/track).
    ///
    /// WHY THIS EXISTS:
    /// - Keeps the plug-in assembly lightweight by avoiding a dependency on Microsoft.ApplicationInsights SDK.
    ///
    /// IMPORTANT NOTES / LIMITATIONS:
    /// - This is a "best effort" sender. It does not implement batching, retries/backoff, or offline storage.
    /// - Network calls from Dataverse plug-ins may fail due to sandbox/network policies.
    /// - Synchronous HTTP calls can increase execution time; use minimal timeouts.
    /// - For production-grade telemetry, consider an async export pattern (queue/event stream) and/or
    ///   an approved telemetry pipeline.
    /// </summary>
    public class SimpleTelemetryClient
    {
        // Static reuse to reduce overhead in the plug-in execution context.
        // NOTE: In Dataverse sandbox, process recycling can still occur; treat as "best effort".
        private static HttpClient _httpClient;
        private static SimpleTelemetryClient _instance;

        private readonly string _instrumentationKey;
        private readonly string _ingestionUrl;

        private SimpleTelemetryClient(string connectionString)
        {
            var parts = ParseConnectionString(connectionString);

            if (!parts.TryGetValue("InstrumentationKey", out _instrumentationKey) ||
                string.IsNullOrWhiteSpace(_instrumentationKey))
            {
                throw new InvalidOperationException("Connection string missing InstrumentationKey.");
            }

            if (!parts.TryGetValue("IngestionEndpoint", out var ingestionEndpoint) ||
                string.IsNullOrWhiteSpace(ingestionEndpoint))
            {
                throw new InvalidOperationException("Connection string missing IngestionEndpoint.");
            }

            // Example: https://dc.services.visualstudio.com/v2/track
            _ingestionUrl = ingestionEndpoint.TrimEnd('/') + "/v2/track";
        }

        /// <summary>
        /// Singleton-style factory:
        /// - Parses the connection string once
        /// - Reuses HttpClient
        ///
        /// SECURITY:
        /// - The connection string should be provided via Secure Configuration.
        /// - Never log the connection string.
        /// </summary>
        public static SimpleTelemetryClient GetClient(string connectionString)
        {
            if (_instance == null)
            {
                _instance = new SimpleTelemetryClient(connectionString);
            }

            if (_httpClient == null)
            {
                _httpClient = new HttpClient
                {
                    // Keep this small – plug-in sandbox has a tight execution budget.
                    // A short timeout makes telemetry "best effort" and reduces business impact.
                    Timeout = TimeSpan.FromMilliseconds(800)
                };
            }

            return _instance;
        }

        private static Dictionary<string, string> ParseConnectionString(string connectionString)
        {
            var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            if (string.IsNullOrWhiteSpace(connectionString))
                return map;

            foreach (var part in connectionString.Split(';'))
            {
                if (string.IsNullOrWhiteSpace(part)) continue;

                var kv = part.Split(new[] { '=' }, 2);
                if (kv.Length == 2)
                {
                    map[kv[0].Trim()] = kv[1].Trim();
                }
            }

            return map;
        }

        /// <summary>
        /// Sends a "trace" (MessageData) style telemetry item.
        /// Use this for human-readable breadcrumbs in troubleshooting.
        /// </summary>
        public void TrackTrace(string name, string message, Dictionary<string, string> properties = null)
        {
            var envelope = CreateEnvelope(
                typeName: "Message",
                baseType: "MessageData",
                name: name,
                message: message,
                properties: properties ?? new Dictionary<string, string>());

            Send(envelope);
        }

        /// <summary>
        /// Sends an "event" (EventData) style telemetry item.
        /// Use this for business/behavioral milestones (e.g., EntityCreated).
        /// </summary>
        public void TrackEvent(string name, Dictionary<string, string> properties = null)
        {
            var envelope = CreateEnvelope(
                typeName: "Event",
                baseType: "EventData",
                name: name,
                message: null,
                properties: properties ?? new Dictionary<string, string>());

            Send(envelope);
        }

        private object CreateEnvelope(
            string typeName,
            string baseType,
            string name,
            string message,
            Dictionary<string, string> properties)
        {
            // CAUTION:
            // Application Insights imposes limits on property sizes/counts. Keep payloads small.
            // For production, consider enforcing strict limits and dropping disallowed fields.

            var baseData = new Dictionary<string, object>
            {
                ["ver"] = 2,
                ["name"] = name,
                ["properties"] = properties
            };

            if (!string.IsNullOrEmpty(message))
            {
                baseData["message"] = message;
            }

            // This matches the Application Insights v2/track envelope format (simplified).
            return new
            {
                time = DateTime.UtcNow.ToString("o"),
                iKey = _instrumentationKey,
                name = $"Microsoft.ApplicationInsights.{typeName}",
                tags = new Dictionary<string, object>
                {
                    // These are sample tags for grouping in App Insights.
                    // You can enrich with more tags (cloud role, environment, version, etc.).
                    ["ai.cloud.roleInstance"] = "Dataverse-Plugin",
                    ["ai.cloud.role"] = "Dataverse"
                },
                data = new
                {
                    baseType = baseType,
                    baseData = baseData
                }
            };
        }

        private void Send(object envelope)
        {
            try
            {
                // NOTE:
                // This is intentionally synchronous to keep the sample simple.
                // In production, consider avoiding sync HTTP in plug-ins.
                var json = JsonConvert.SerializeObject(envelope);
                var content = new StringContent(json, Encoding.UTF8, "application/json");

                var response = _httpClient.PostAsync(_ingestionUrl, content)
                                          .GetAwaiter()
                                          .GetResult();

                // We intentionally ignore non-success responses to avoid impacting the transaction.
                // For production, you may want controlled logging, sampling, or health metrics.
            }
            catch
            {
                // Swallow all exceptions – telemetry should never break the business operation.
                // For production, you might add lightweight internal tracing (still best effort).
            }
        }
    }
}
