# BlindSpend · API components (C4 level 3)

```mermaid
%%{init: {'theme':'base','flowchart':{'curve':'basis','nodeSpacing':45,'rankSpacing':70,'padding':18},'themeVariables':{'fontFamily':'-apple-system, Helvetica Neue, Helvetica, sans-serif','fontSize':'14px','lineColor':'#c7c7cc','edgeLabelBackground':'#ffffff','textColor':'#1d1d1f','clusterBkg':'#ffffff','clusterBorder':'#d1d1d6'}}}%%
flowchart LR
  web("Web app [Container · React, TypeScript]")

  subgraph api["API [Container · ASP.NET Core]"]
    direction LR
    ctrlQ("QuestionsController [REST controller] Receives questions")
    ctrlS("SyncController [REST controller] Starts the import")
    ctrlT("TransactionsController [REST controller] Lists and corrects")
    ctrlR("Categories, Spending, TransparencyLog [REST controllers] Read-only views")
    auth("Cookie session + CSRF check [ASP.NET Core Identity] Every route except register and login")
    assistant("AssistantService [Microsoft.Extensions.AI] Orchestrates function calling")
    functions("BudgetFunctions [Typed C# functions] The only actions the AI may trigger")
    sync("SyncService [C# service] Imports and deduplicates")
    categ("CategorisationService [C# service] Aggregator → MCC → rules → ML.NET → AI (card payments only)")
    ml("MlClassifier [ML.NET] Classifies locally")
    provider("IBankDataProvider [C# interface] TinkProvider, FakeDataProvider")
    privacy("PrivacyFilter [C# service] Aggregates, rounds, anonymises")
    journal("TransparencyLogger [C# service] Records every send")
    chat("IChatClient [Microsoft.Extensions.AI] Swappable model client")
    dbctx("AppDbContext [EF Core] Data access")
  end

  db[("Database [PostgreSQL]")]
  bank("Bank aggregator [Tink in V1]")
  llm("AI model [Ollama locally]")

  web -- "JSON/HTTPS, session cookie" --> auth
  auth -- "Signed-in requests" --> ctrlQ & ctrlS & ctrlT & ctrlR
  auth -- "Checks accounts" --> dbctx
  ctrlQ -- "Forwards" --> assistant
  assistant -- "Runs the call" --> functions
  functions -- "Computes totals" --> dbctx
  functions -- "Raw result" --> privacy
  assistant -- "Question" --> privacy
  ctrlS -- "Starts" --> sync
  sync -- "Fetches" --> provider
  sync -- "Saves" --> dbctx
  sync -- "Categorises" --> categ
  ctrlT -- "Reads, corrects" --> dbctx
  ctrlR -- "Reads" --> dbctx
  categ -- "MCC and rules" --> dbctx
  categ -- "Unresolved cases" --> ml
  categ -- "Last resort" --> privacy
  privacy -- "Logs" --> journal
  privacy -- "Only path to the AI" --> chat
  journal -- "Writes" --> dbctx
  provider -- "JSON/HTTPS" --> bank
  chat -- "HTTP" --> llm
  dbctx -- "SQL" --> db

  subgraph legend["Legend"]
    direction TB
    l1("API component")
    l2("Container or external system")
    l3("Privacy checkpoint")
  end

  classDef ext fill:#f5f5f7,stroke:#f5f5f7,color:#1d1d1f
  classDef core fill:#1d1d1f,stroke:#1d1d1f,color:#ffffff
  classDef guard fill:#ffffff,stroke:#0071e3,stroke-width:4px,color:#1d1d1f
  class web,db,bank,llm,l2 ext
  class auth,ctrlQ,ctrlS,ctrlT,ctrlR,assistant,functions,sync,categ,ml,provider,journal,chat,dbctx,l1 core
  class privacy,l3 guard
```
