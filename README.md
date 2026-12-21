# Enterprise RAG with Model Context Protocol (MCP)

A reference implementation of an **Enterprise Retrieval-Augmented Generation (RAG) platform** built with **.NET 10**, **Microsoft Agent Framework**, **Model Context Protocol (MCP)**, and **Microsoft Azure** (Azure AI Search, Azure Blob Storage, Microsoft Foundry, and Microsoft Entra ID).

> **Architectural Companion:** This repository serves as the practical implementation reference for the broader cloud-native system design documented in [Agentic_RAG_System](https://github.com/skowragn/Agentic_RAG_System).

---

## 1. Architecture Overview

Instead of tightly coupling data retrieval to a single chat backend, the platform separates **Data & Tool Capabilities** (`Knowledge_MCP_Server`) from **User Experience & Orchestration** (`RAG_API` acting as a Backend-for-Frontend):

* **Platform Reusability:** Any authorized MCP client (Web BFF, VS Code / GitHub Copilot, Claude Desktop, or autonomous background agents) can discover and invoke the same knowledge tools (`SearchKnowledge`, `FindImage`, `GenerateImage`).
* **Zero-Trust Security Boundary:** The LLM never receives user or group identifiers as tool arguments (eliminating Prompt Injection risks for data access). Instead, JWT identity claims (`oid`, `groups`) are validated inside the MCP Server and enforced via hard OData security filters in Azure AI Search.
* **Horizontal Scalability:** `Knowledge_MCP_Server` runs with stateless HTTP transport (`Stateless = true`), allowing effortless horizontal scaling behind load balancers without sticky sessions.

```mermaid
flowchart LR
    subgraph Clients["Clients & Identity"]
        direction TB
        UI["Angular Web UI<br/>(SSE Streaming & Upload)"]
        ExtMCP["External MCP Clients<br/>(VS Code, Claude Desktop)"]
        Entra["Microsoft Entra ID<br/>(OAuth 2.1 / JWT Claims: oid, groups)"]
    end

    subgraph BFF["RAG_API (.NET 10 BFF & Orchestration)"]
        direction TB
        SSE["SSE Streaming Controllers<br/>(Ask, Chat, Image)"]
        Agents["Orchestration Agents<br/>(Rewriter, Grounded, ImageAgent)"]
        MCPClient["McpClientFactory<br/>(JWT Forwarding)"]
    end

    subgraph MCPServer["Knowledge_MCP_Server (Stateless HTTP)"]
        direction TB
        UserCtx["UserContext<br/>(JWT Validation & OData Filter Builder)"]
        Tools["MCP Tools Registry<br/>(SearchKnowledge, FindImage, GenerateImage)"]
        IngestCtrl["REST Ingestion Controllers<br/>(Documents & Images)"]
    end

    subgraph Azure["Azure Cloud Data & AI"]
        direction TB
        AISearch[("Azure AI Search<br/>(Hybrid + Semantic + OData ACL)")]
        Blob[("Azure Blob Storage<br/>(Private Containers + ownerId Metadata)")]
        Indexer["Search Indexer & Skillset<br/>(Split, Embed, IndexProjections)"]
        Foundry["Microsoft Foundry<br/>(Chat, Vision & Embedding Models)"]
    end

    %% Authentication Flows
    UI -.->|"1. Auth (OIDC)"| Entra
    ExtMCP -.->|"Auth (OIDC)"| Entra

    %% Client to Backend / MCP
    UI -->|"2. HTTPS + SSE + Bearer JWT"| SSE
    ExtMCP -->|"MCP (JSON-RPC) + Bearer JWT"| Tools

    %% BFF Internal & Outbound
    SSE --> Agents
    Agents --> MCPClient
    Agents -->|"Chat & Vision Streaming"| Foundry
    MCPClient -->|"3. MCP (HTTP Stateless) + Forwarded JWT"| Tools

    %% MCP Server Security & Data Access
    Tools --> UserCtx
    UserCtx -->|"4. Hybrid Search + Hard OData Filter<br/>(ownerId / groupIds)"| AISearch
    Tools -->|"Read/Write Blobs"| Blob
    IngestCtrl -->|"Upload + ownerId Metadata"| Blob
    IngestCtrl -->|"Caption & Embed Images"| Foundry

    %% Async Indexing Pipeline
    Blob -->|"5. Content & Metadata"| Indexer
    Indexer -->|"Embeddings"| Foundry
    Indexer -->|"Upsert Chunks + ACLs"| AISearch
```

---

## 2. Solution Structure

```text
src/
├── Agents.Domain/             # Shared Microsoft Foundry clients & AI configuration
├── Knowledge.Domain.Models/   # Shared DTOs, retrieval contracts & options
├── Knowledge_MCP_Server/      # Stateless MCP Server, Security Trimming, Ingestion & Azure SDKs
└── RAG_API/                   # BFF, SSE Streaming, Query Rewriting & MCP Client orchestration
```

---

## 3. End-to-End Request & Security Flow

Every user query propagates the caller's identity from the UI through the BFF to the MCP Server, ensuring document-level access control before any context reaches the LLM:

```mermaid
sequenceDiagram
    autonumber
    actor User as User (Angular Web UI)
    participant Entra as Microsoft Entra ID
    participant BFF as RAG_API (.NET 10 BFF)
    participant Foundry as Microsoft Foundry (LLM)
    participant MCP as Knowledge_MCP_Server
    participant Search as Azure AI Search

    User->>Entra: 1. Authenticate (OIDC / OAuth 2.1)
    Entra-->>User: Access Token (JWT with oid & groups)

    User->>BFF: 2. POST /api/ask/stream (Question + History)<br/>Authorization: Bearer <JWT>
    activate BFF
    BFF->>BFF: Validate JWT & Start SSE Stream
    BFF-->>User: SSE event: status ("Understanding question…")

    opt Conversation History Exists
        BFF->>Foundry: 3. Rewriter Agent: Rewrite follow-up query
        Foundry-->>BFF: Standalone Question
    end

    BFF-->>User: SSE event: status ("Searching documents…")

    BFF->>MCP: 4. MCP CallTool("SearchKnowledge", query)<br/>Forwarded Header: Authorization: Bearer <JWT>
    activate MCP
    MCP->>MCP: Validate JWT & Extract Claims (UserContext)<br/>Build OData Filter: ownerId eq '...' or groupIds/any(...)
    MCP->>Search: 5. Hybrid + Semantic Search + Hard OData Security Filter
    Search-->>MCP: Authorized Chunks (with RerankerScore)
    MCP-->>BFF: Filtered SearchHit[]
    deactivate MCP

    BFF->>BFF: Guardrail: Filter by MinRerankerScore >= 1.0

    alt No Relevant / Authorized Chunks Found
        BFF-->>User: SSE event: token ("I couldn't find that in the documents.")
        BFF-->>User: SSE event: done
    else Relevant Chunks Found
        BFF-->>User: SSE event: status ("Writing answer…")
        BFF->>Foundry: 6. Grounded Agent: Stream Answer from Sources [1..N]
        loop Token-by-Token Streaming
            Foundry-->>BFF: Text Chunk
            BFF-->>User: SSE event: token (delta)
        end
        BFF->>BFF: CitedBy(): Regex verify used citations, [2]
        BFF-->>User: SSE event: citations (Filtered Citation[])
        BFF-->>User: SSE event: done
    end
    deactivate BFF
```

---

## 4. Key Enterprise Engineering Pillars

### 1. Security Trimming & ACL Propagation
* **Ingestion:** When documents or images are uploaded (`DocumentsController`, `ImageController`), the caller's `oid` claim is stored in Azure Blob Storage metadata (`ownerId`). Azure AI Search `IndexProjections` automatically propagates `ownerId` and `groupIds` onto every generated vector chunk.
* **Retrieval:** `UserContext` extracts claims from `HttpContext.User` inside `Knowledge_MCP_Server` and constructs a deterministic OData filter (`ownerId eq '<oid>' or groupIds/any(...)`), preventing unauthorized chunks from ever entering the LLM context window.

### 2. Deterministic Hallucination Guardrails
* **Conversational Query Rewriting:** Multi-turn follow-up questions are rewritten into standalone search queries by a dedicated `Rewriter` agent before retrieval.
* **Semantic Reranker Thresholding:** Chunks scoring below `MinRerankerScore = 1.0` (on a 0–4 scale) are discarded. If no chunk meets the threshold, the system short-circuits without calling the generative model.
* **Citation Verification (`CitedBy`):** Responses are grounded strictly in numbered sources (`[1]`, `[2]`), and a post-processing regex filter strips any unused references before sending the `citations` SSE event to the client.

### 3. Multimodal RAG & Tool Calling
* **Image Indexing:** Uploaded images are stored in a private Blob container, described via a Vision LLM (`ImageKnowledge`), embedded, and indexed alongside text chunks (`isImage = true`).
* **Visual Q&A & Generation:** `FindImage` retrieves authorized images for visual reasoning, while `GenerateImage` enables autonomous tool calling from `ImageAgent` to create, store, and index new assets on demand.

### 4. Low-Latency UX via Server-Sent Events (SSE)
* Rather than blocking on full LLM completion, `RAG_API` streams granular lifecycle events (`status`, `citations`, `token`, `done`) over HTTP, minimizing perceived **Time-To-First-Token (TTFT)**.

---

## 5. Production Readiness & Local Development Roadmap

* **Local Orchestration (.NET Aspire):** Can be wired into a `.NET Aspire AppHost` using **Azurite** for local Blob Storage emulation, **Ollama** for local LLM/embedding inference, and **OpenTelemetry** distributed tracing across `RAG_API` and `Knowledge_MCP_Server`.
* **Token Exchange:** For multi-service deployments, `McpClientFactory` is designed to plug into **Microsoft Entra ID On-Behalf-Of (OBO)** flow to exchange frontend tokens for down-scoped `mcp.read` tokens.
* **Resilience & FinOps:** Outbound calls to Microsoft Foundry and MCP endpoints can be wrapped with `Microsoft.Extensions.Http.Resilience` (Polly exponential backoff for HTTP 429 throttling) and fronted by Azure API Management for token quota governance.
