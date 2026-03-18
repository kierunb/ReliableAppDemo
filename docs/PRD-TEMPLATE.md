# PRD: [Feature Name]

> **Status:** Draft | In Review | Approved | In Progress | Completed
> **Author:** [Full name]
> **Created:** YYYY-MM-DD
> **Last updated:** YYYY-MM-DD

---

## 1. Summary

Brief description of the feature (2–3 sentences). Explain what we are building and why.

## 2. Context and Problem

- What problem are we solving?
- What are the current limitations or user pain points?
- What data or signals indicate the need for this change?

## 3. Goals and Success Metrics

| Goal | Metric (KPI) | Target Value |
|------|--------------|--------------|
| Example: Reduce checkout time | Average checkout duration | < 30 s |

## 4. Target Users

| Role | Description | Impact |
|------|-------------|--------|
| Call Center Agent | Assists customers over the phone | … |
| Administrator | Manages concerts and system settings | … |
| Anonymous User | Browses the concert catalog | … |

## 5. User Stories

### 5.1 [Story Name]

> As a **[role]**, I want to **[action]**, so that **[benefit]**.

**Acceptance Criteria:**

- [ ] …
- [ ] …

### 5.2 [Story Name]

> As a **[role]**, I want to **[action]**, so that **[benefit]**.

**Acceptance Criteria:**

- [ ] …
- [ ] …

## 6. Functional Requirements

| ID | Requirement | Priority (MoSCoW) |
|----|-------------|---------------------|
| FR-01 | … | Must |
| FR-02 | … | Should |
| FR-03 | … | Could |

## 7. Non-Functional Requirements

| Category | Requirement |
|----------|-------------|
| Performance | API response time < 200 ms (p95) |
| Availability | SLA 99.9% |
| Security | Authentication via Microsoft Entra ID |
| Scalability | Support up to X concurrent users |
| Compliance | … |

## 8. Scope

### In Scope

- …
- …

### Out of Scope

- …
- …

## 9. Solution Design (High-Level)

Describe the technical approach in the context of the existing architecture:

```
┌──────────────────┐     HTTP/Polly      ┌──────────────────────┐
│  Web.CallCenter   │ ──────────────────► │  Web.CallCenter.Api  │
│  (MVC frontend)   │                     │  (REST API backend)  │
└──────────────────┘                      └──────────┬───────────┘
                                                     │
                                          ┌──────────┴───────────┐
                                          │  Relecloud.Web.Models │
                                          └────────────────────────┘
```

- New API endpoints: …
- New models / entities: …
- UI changes: …
- Infrastructure changes (Bicep): …

## 10. Dependencies

| Dependency | Type | Status |
|------------|------|--------|
| Example: Azure Search index update | Infrastructure | Not started |

## 11. Risks and Constraints

| Risk | Likelihood | Impact | Mitigation |
|------|------------|--------|------------|
| … | Low / Medium / High | Low / Medium / High | … |

## 12. Implementation Plan

| Phase | Description | Estimated Duration |
|-------|-------------|--------------------|
| 1 – Design | Detailed technical design | … |
| 2 – Implementation | Coding and unit tests | … |
| 3 – Testing | Integration and E2E tests | … |
| 4 – Deployment | Staging → Production | … |

## 13. Open Questions

- [ ] …
- [ ] …

---

## Change Log

| Date | Author | Description |
|------|--------|-------------|
| YYYY-MM-DD | … | Document created |
