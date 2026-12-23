# BlindSpend · Data model (V1)

```mermaid
erDiagram
  APP_USER ||--o{ ACCOUNT : "owns"
  APP_USER ||--o{ CATEGORY_RULE : "owns"
  APP_USER ||--o{ AI_EXCHANGE_LOG : "owns"
  ACCOUNT ||--o{ TRANSACTION : "contains"
  CATEGORY ||--o{ TRANSACTION : "classifies"
  CATEGORY ||--o{ CATEGORY : "parent of"
  CATEGORY ||--o{ CATEGORY_RULE : "target of"
  CATEGORY ||--o{ MCC_MAPPING : "target of"
  AI_EXCHANGE_LOG }o--o{ TRANSACTION : "aggregates"

  ACCOUNT {
    guid Id PK
    guid UserId FK
    string Provider
    string ExternalId
    string Name
    string IbanMasked
    string Currency
  }
  TRANSACTION {
    guid Id PK
    guid AccountId FK
    string Provider
    string ExternalId
    decimal Amount
    string Currency
    date BookingDate
    date ValueDate
    string RawLabel
    string Merchant
    string Mcc
    string ProviderCategory
    string Status
    guid CategoryId FK
    string CategorySource
  }
  CATEGORY {
    guid Id PK
    string Name
    guid ParentId FK
  }
  MCC_MAPPING {
    string Mcc PK
    guid CategoryId FK
  }
  CATEGORY_RULE {
    guid Id PK
    guid UserId FK
    string Pattern
    guid CategoryId FK
  }
  AI_EXCHANGE_LOG {
    guid Id PK
    guid UserId FK
    datetime CreatedAt
    string Question
    string FunctionCalled
    string PayloadSent
  }
  APP_USER {
    guid Id PK
    string Email
    string PasswordHash
    int AccessFailedCount
    datetime LockoutEnd
  }
```

`AI_EXCHANGE_LOG` has no foreign key to transactions: it stores aggregated totals, never a link to an individual transaction.

`APP_USER` (table `AspNetUsers`) is managed by ASP.NET Core Identity and lives in Infrastructure, not in the domain. Every query is filtered by the signed-in user; transactions follow the owner of their account. Categories and MCC mappings are shared by everyone.
