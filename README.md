# AI RAG Applicant Matching Demo (.NET Proof of Concept)

## Overview
This project is a proof of concept that demonstrates Retrieval-Augmented Generation (RAG) in .NET using local infrastructure.

The demo indexes a single applicant profile (skills, roles, responsibilities) into a vector database, then evaluates how well that applicant matches a provided job description.

It is designed to show the core RAG pattern end to end:

- Ingest domain data
- Embed and store vectors
- Retrieve relevant context for a query
- Generate a grounded response (or deterministic fallback if generation is slow or unavailable)

## What This Project Uses

- .NET console app for orchestration and CLI workflow
- Ollama for local embedding and chat models
- Qdrant for vector storage and similarity search
- Docker Compose for local infrastructure startup

## How It Works

### 1. Ingestion Flow

- The app reads applicant profile data from JSON.
- It chunks each entry into retrieval-friendly text.
- It generates embeddings using Ollama.
- It upserts vectors plus metadata into Qdrant.

### 2. Matching Flow

- The app embeds the incoming job description.
- It searches Qdrant for the most relevant applicant chunks.
- It builds a grounded prompt with retrieved evidence and citations.
- It asks the chat model to produce a structured fit analysis.

### 3. Resilience Behavior

- If chat generation times out or fails, the app returns a deterministic, evidence-based report instead of crashing.
- This fallback still uses embedding plus retrieval results, so output remains grounded in indexed data.

## Project Goals (POC Scope)

- Demonstrate practical RAG wiring in a .NET app
- Keep dependencies local and easy to run
- Show explainable output via evidence citations
- Provide a baseline that can evolve into production patterns later

## Prerequisites

- .NET SDK 10.x
- Docker Desktop (or Docker Engine plus Compose)
- Internet access for first model pull (unless models are already cached)
- Optional: corporate root certificate setup in Docker if your network does TLS interception

## Launch and Run

### 1. Start infrastructure

From the repository root:

```powershell
docker compose up -d qdrant ollama
```

### 2. Pull required Ollama models

```powershell
docker compose up ollama-setup
```

This pulls:

- llama3.1 for chat generation
- nomic-embed-text for embeddings

### 3. Verify Ollama models (optional)

```powershell
Invoke-RestMethod -Uri http://localhost:11434/api/tags -Method Get | ConvertTo-Json -Depth 8
```

### 4. Ingest applicant data

```powershell
dotnet run --project RagDemo/RagDemo.csproj -- ingest
```

Expected result:

- Applicant profile entries are chunked and embedded
- Vectors are upserted to the applicant_profile collection in Qdrant

### 5. Run a job-description match

```powershell
dotnet run --project RagDemo/RagDemo.csproj -- match "Senior .NET engineer role needing ASP.NET Core APIs, Docker, CI/CD, system design, and mentoring responsibilities"
```

Expected result:

- Match score band
- Best-fit skills
- Relevant roles
- Responsibilities evidence
- Skill gaps and recommendation
- Evidence citations

### 6. Optional interactive mode

```powershell
dotnet run --project RagDemo/RagDemo.csproj -- interactive
```

Then paste job descriptions repeatedly and type exit to quit.

## Configuration

Application settings are driven by appsettings plus environment overrides (prefix RAGDEMO__).

Typical values include:

- Ollama base URL
- Qdrant base URL
- Chat model name
- Embedding model name
- Collection name
- TopK retrieval size
- Minimum similarity score
- Applicant data file path

## Troubleshooting

### Ollama not reachable

- Check containers with docker compose ps
- Ensure port 11434 is mapped and container is Up

### Models missing

- Re-run setup: docker compose up ollama-setup
- Verify tags endpoint returns llama3.1 and nomic-embed-text

### Chat timeout

- The app falls back to deterministic evidence output automatically
- This still demonstrates RAG retrieval, even when chat synthesis is slow

### Corporate TLS or certificate issues

- If model pull fails with certificate errors, import your corporate root CA into the Ollama container trust store and restart containers

## What This POC Is Not

- Not production-ready security or auth
- Not multi-candidate ranking
- Not a full ATS or recruiting workflow
- Not optimized for latency or cost at scale

## Next Iteration Ideas

- Add structured scoring rubric with weighted criteria
- Add multiple applicants and ranking comparisons
- Add richer document ingestion (PDF or Office)
- Add API or web UI on top of the console workflow
- Add automated evaluation set for regression testing
