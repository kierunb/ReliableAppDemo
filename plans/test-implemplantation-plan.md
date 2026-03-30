# Plan: API Controller Unit Test Suite

## Problem Statement

The 5 API controllers in `src/Relecloud.Web.CallCenter.Api/Controllers/` have zero test coverage. We need a comprehensive unit test suite covering happy paths, validation failures, not-found scenarios, and exception handling for each controller.

## Approach

- Use **xUnit** (already in `Relecloud.Tests.csproj`) with **Moq** for mocking service interfaces.
- Follow the project's `MethodName_Condition_ExpectedResult()` naming convention.
- Each controller gets its own test class in `src/Relecloud.Tests/Controllers/`.
- Mock all injected dependencies (`IConcertRepository`, `ITicketManagementService`, `IPaymentGatewayService`, `IConcertSearchService`, `ITicketImageService`).
- Use `Microsoft.Extensions.Logging.Abstractions.NullLogger<T>` to supply loggers without noise.

## Pre-requisites (Test Project Changes)

Add to `Relecloud.Tests.csproj`:
- **PackageReference**: `Moq` (latest stable)
- **ProjectReference**: `Relecloud.Web.CallCenter.Api` (brings in controllers, services, infrastructure)
- **ProjectReference**: `Relecloud.Web.Models` (brings in models, DTOs)

---

## Test Files & Cases

### 1. `ConcertControllerTests.cs` (~16 tests)

**Controller under test:** `ConcertController(ILogger, ITicketManagementService, IConcertRepository)`

| Method | Test Name | Scenario |
|--------|-----------|----------|
| `GetAsync` | `GetAsync_ConcertExists_ReturnsOkWithConcert` | Concert found, ticket count populated |
| `GetAsync` | `GetAsync_ConcertNotFound_ReturnsNotFound` | Repository returns null |
| `GetAsync` | `GetAsync_RepositoryThrows_ReturnsProblem` | Exception from repository |
| `GetAsync` | `GetAsync_TicketServiceReturnsError_ThrowsInvalidOperation` | `CountAvailableTicketsResult.ErrorMessage` non-empty triggers guard clause |
| `CreateAsync` | `CreateAsync_ValidConcert_ReturnsCreatedAtRoute` | Valid model, creates successfully |
| `CreateAsync` | `CreateAsync_InvalidModelState_ReturnsBadRequestWithErrors` | ModelState has errors |
| `CreateAsync` | `CreateAsync_VisibleConcertWithNoTickets_ReturnsBadRequest` | `IsVisible=true` but no tickets available |
| `CreateAsync` | `CreateAsync_RepositoryThrows_ReturnsProblem` | Exception from repository |
| `UpdateAsync` | `UpdateAsync_ValidUpdate_ReturnsAccepted` | Existing concert, valid model |
| `UpdateAsync` | `UpdateAsync_ConcertNotFound_ReturnsNotFound` | Concert doesn't exist |
| `UpdateAsync` | `UpdateAsync_InvalidModelState_ReturnsBadRequest` | ModelState errors |
| `UpdateAsync` | `UpdateAsync_VisibleConcertChangingTicketCount_ReturnsBadRequest` | Visible concert with mismatched ticket count |
| `UpdateAsync` | `UpdateAsync_VisibleWithNoTicketsAvailable_ReturnsBadRequest` | Visible but 0 available tickets |
| `UpdateAsync` | `UpdateAsync_RepositoryThrows_ReturnsProblem` | Exception scenario |
| `DeleteAsync` | `DeleteAsync_InvisibleConcertNoSoldTickets_ReturnsOk` | Happy path delete |
| `DeleteAsync` | `DeleteAsync_ConcertNotFound_ReturnsNotFound` | Concert doesn't exist |
| `DeleteAsync` | `DeleteAsync_VisibleConcert_ReturnsBadRequest` | Cannot delete visible concert |
| `DeleteAsync` | `DeleteAsync_TicketsSold_ReturnsBadRequest` | Cannot delete concert with sold tickets |
| `DeleteAsync` | `DeleteAsync_RepositoryThrows_ReturnsProblem` | Exception scenario |
| `GetUpcomingConcertsAsync` | `GetUpcomingConcertsAsync_DefaultCount_ReturnsAllConcerts` | Returns IAsyncEnumerable of concerts |
| `GetConcertsByIdAsync` | `GetConcertsByIdAsync_ValidJsonIds_ReturnsConcerts` | Deserializes IDs and returns concerts |
| `GetConcertsByIdAsync` | `GetConcertsByIdAsync_InvalidJson_ReturnsEmptyCollection` | Malformed JSON → empty list |

### 2. `ImageControllerTests.cs` (~4 tests)

**Controller under test:** `ImageController(ITicketImageService, ILogger)`

| Method | Test Name | Scenario |
|--------|-----------|----------|
| `GetTicketImage` | `GetTicketImage_ValidImageName_ReturnsFileResult` | Returns stream as octet-stream |
| `GetTicketImage` | `GetTicketImage_NullOrEmptyName_ReturnsBadRequest` | Null/empty imageName |
| `GetTicketImage` | `GetTicketImage_ServiceThrows_ReturnsProblem` | Exception from image service |

### 3. `SearchControllerTests.cs` (~5 tests)

**Controller under test:** `SearchController(ILogger, IConcertSearchService)`

| Method | Test Name | Scenario |
|--------|-----------|----------|
| `SearchConcertsAsync` | `SearchConcertsAsync_ValidRequest_ReturnsOkWithResults` | Successful search |
| `SearchConcertsAsync` | `SearchConcertsAsync_ServiceThrows_ReturnsProblem` | Exception from search service |
| `SuggestConcertsAsync` | `SuggestConcertsAsync_ValidQuery_ReturnsOkWithSuggestions` | Successful suggestions |
| `SuggestConcertsAsync` | `SuggestConcertsAsync_EmptyQuery_ReturnsOkWithEmptyResults` | Empty query still succeeds |
| `SuggestConcertsAsync` | `SuggestConcertsAsync_ServiceThrows_ReturnsProblem` | Exception from search service |

### 4. `TicketControllerTests.cs` (~12 tests)

**Controller under test:** `TicketController(ILogger, IConcertRepository, ITicketManagementService, IPaymentGatewayService)`

| Method | Test Name | Scenario |
|--------|-----------|----------|
| `GetAsync` | `GetAsync_TicketExists_ReturnsOkWithTicket` | Ticket found |
| `GetAsync` | `GetAsync_TicketNotFound_ReturnsNotFound` | Repository returns null |
| `GetAsync` | `GetAsync_RepositoryThrows_ReturnsProblem` | Exception |
| `GetAllTicketsAsync` | `GetAllTicketsAsync_ValidUser_ReturnsOkWithPagedResult` | Returns paged tickets |
| `GetAllTicketsAsync` | `GetAllTicketsAsync_RepositoryThrows_ReturnsProblem` | Exception |
| `PurchaseTicketsAsync` | `PurchaseTicketsAsync_ValidRequest_ReturnsAccepted` | Full happy path: pre-auth → customer → reserve → capture |
| `PurchaseTicketsAsync` | `PurchaseTicketsAsync_InvalidModelState_ReturnsBadRequest` | ModelState invalid |
| `PurchaseTicketsAsync` | `PurchaseTicketsAsync_NullPaymentDetails_ReturnsBadRequest` | Missing payment details |
| `PurchaseTicketsAsync` | `PurchaseTicketsAsync_NullConcertIds_ReturnsBadRequest` | Missing concert ticket details |
| `PurchaseTicketsAsync` | `PurchaseTicketsAsync_EmptyUserId_ReturnsBadRequest` | Missing userId |
| `PurchaseTicketsAsync` | `PurchaseTicketsAsync_PreAuthFails_ReturnsBadRequest` | Payment pre-auth returns InsufficientFunds |
| `PurchaseTicketsAsync` | `PurchaseTicketsAsync_ReserveTicketsFails_ReturnsBadRequest` | Ticket reservation fails (NotEnoughTicketsRemaining) |
| `PurchaseTicketsAsync` | `PurchaseTicketsAsync_ExistingCustomer_UsesExistingCustomerId` | Customer found by email, no new customer created |
| `PurchaseTicketsAsync` | `PurchaseTicketsAsync_RepositoryThrows_ReturnsProblem` | Exception |

### 5. `UserControllerTests.cs` (~5 tests)

**Controller under test:** `UserController(ILogger, IConcertRepository)`

| Method | Test Name | Scenario |
|--------|-----------|----------|
| `GetAsync` | `GetAsync_UserExists_ReturnsOkWithUser` | User found |
| `GetAsync` | `GetAsync_UserNotFound_ReturnsNotFound` | Repository returns null |
| `GetAsync` | `GetAsync_RepositoryThrows_ReturnsProblem` | Exception |
| `CreateOrUpdateUserAsync` | `CreateOrUpdateUserAsync_ValidModel_ReturnsAccepted` | Happy path |
| `CreateOrUpdateUserAsync` | `CreateOrUpdateUserAsync_InvalidModelState_ReturnsBadRequest` | ModelState invalid |
| `CreateOrUpdateUserAsync` | `CreateOrUpdateUserAsync_RepositoryThrows_ReturnsProblem` | Exception |

---

## Implementation Notes

- **IAsyncEnumerable tests** (`GetUpcomingConcertsAsync`, `GetConcertsByIdAsync`): Collect results via `await foreach` into a list.
- **ModelState errors**: Manually add model state errors via `controller.ModelState.AddModelError(...)`.
- **Guard clause tests**: Verify that when `IServiceProviderResult.ErrorMessage` is non-empty, the controller throws `InvalidOperationException`.
- **No authorization tests**: Controller-level `[Authorize]` attributes are tested via integration tests, not unit tests. We test only the action method logic.
- **Approximate total: ~42 unit tests across 5 test files.**

## Files to Create/Modify

| Action | Path |
|--------|------|
| Modify | `src/Relecloud.Tests/Relecloud.Tests.csproj` (add Moq + project refs) |
| Create | `src/Relecloud.Tests/Controllers/ConcertControllerTests.cs` |
| Create | `src/Relecloud.Tests/Controllers/ImageControllerTests.cs` |
| Create | `src/Relecloud.Tests/Controllers/SearchControllerTests.cs` |
| Create | `src/Relecloud.Tests/Controllers/TicketControllerTests.cs` |
| Create | `src/Relecloud.Tests/Controllers/UserControllerTests.cs` |
