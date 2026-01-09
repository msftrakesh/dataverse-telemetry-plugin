# Dataverse Telemetry Plugin (Sample)

A reference Microsoft Dataverse plug-in that demonstrates how to capture business and technical telemetry from Dataverse events and send it to Azure Application Insights.

This repository is intended for **learning, demos, workshops, and customer guidance** on how to:
- Build a Dataverse plug-in
- Register plug-in steps
- Capture contextual telemetry from Dataverse events
- Export telemetry to Azure Application Insights for observability

> ⚠️ **Important:** This is a sample/reference implementation, not a production-ready framework.

---

## 🚦 What This Sample Is (and Is Not)

### ✔ What this sample shows
- How to write a Dataverse plug-in using `IPlugin`
- How to read entity attributes from the execution context
- How to pass secrets securely using Plug-in Step Secure Configuration
- How to send **best-effort** telemetry to Azure Application Insights
- How to correlate telemetry using `OperationId` and `CorrelationId`

### ❌ What this sample is NOT
- A production telemetry pipeline
- A supported Microsoft SDK or official framework
- Optimized for high-throughput or guaranteed delivery
- Designed to handle retries, batching, or offline buffering

---

## 🧩 Scenario Overview

In this sample:
- A Dataverse plug-in runs on **Create (PostOperation)** of a sample entity.
- The plug-in extracts contextual fields (IDs, outcome, timing, etc.).
- Telemetry is sent directly to Azure Application Insights using the ingestion endpoint.
- Failures in telemetry **never block** the Dataverse transaction.

This pattern is commonly used to demonstrate:
- Power Platform observability
- Business telemetry vs. platform telemetry
- AI and non-AI workflow instrumentation
- End-to-end correlation across apps, plug-ins, flows, and services

---

## 🔐 Security & Privacy Considerations (Very Important)

This sample **intentionally includes fields that may be sensitive** (for demo purposes).

Before using this in any real environment, you should:
- ❌ Remove or hash personal identifiers (e.g., email addresses)
- ❌ Avoid sending raw prompt/response text
- ✅ Use Secure Configuration for secrets
- ✅ Apply strict allow-lists for telemetry properties
- ✅ Review retention and access policies in Application Insights

**You are responsible for compliance with your organization’s security and privacy policies.**

---

## ⚙️ Configuration

### Plug-in Registration
- Register the assembly in **Sandbox mode**
- Register a **PostOperation Create** step on your target entity
- Add the Application Insights **connection string** in **Secure Configuration**

> Do NOT store secrets in source code or unsecure configuration.

---

## ⏱ Dataverse Plug-in Execution Notes

Dataverse plug-ins:
- Run under strict execution time limits
- May experience network restrictions
- Should avoid long-running or blocking operations

This sample:
- Uses short HTTP timeouts
- Swallows telemetry exceptions intentionally
- Treats telemetry as **best effort**

For production scenarios, consider:
- Asynchronous export patterns
- Service Bus or Event Hub buffering
- Dedicated telemetry pipelines

---

## 📄 License

This project is licensed under the **MIT License**.  


---

## 🧪 Disclaimer

This repository is provided **as-is**, without warranty of any kind.
Use at your own risk.
