# BlindSpend · Data model (V1)

```mermaid
erDiagram
  ACCOUNT ||--o{ TRANSACTION : "contains"
  CATEGORY ||--o{ TRANSACTION : "classifies"
  CATEGORY ||--o{ CATEGORY : "parent of"
  CATEGORY ||--o{ CATEGORY_RULE : "target of"
  CATEGORY ||--o{ MCC_MAPPING : "target of"
  AI_EXCHANGE_LOG }o--o{ TRANSACTION : "aggregates"

  ACCOUNT {
    guid Id PK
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
    string Pattern
    guid CategoryId FK
  }
  AI_EXCHANGE_LOG {
    guid Id PK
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

`AI_EXCHANGE_LOG` has no foreign key: it stores aggregated totals, never a link to an individual transaction.

`APP_USER` (table `AspNetUsers`) is managed by ASP.NET Core Identity and lives in Infrastructure, not in the domain. It is not linked to the other tables yet: per-user data is the next step.
