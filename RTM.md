# CEMS — Requirements Traceability Matrix (SRS v1.4.0)

**Status legend:** `IMPLEMENTED` = code exists · `TESTED (auto)` = automated test authored in `tests/Cems.Tests`
· `PASSED` = test executed and passed (record date/environment) · `MANUAL` = browser observation · `DEPLOYED` = observed on the live URL.

> Fill the **Evidence** column with the date, environment (Local / CI run # / MonsterASP URL) and result after you run the
> tests and record the demo. An authored test that has not been executed is **not** a passing result (AC-010).

## Use cases

| Use case | Implementation | Verification | Status | Evidence |
| --- | --- | --- | --- | --- |
| UC-001 Browse/search/filter/page/details | `EventsController.Index/Details`, `EventSearchViewModel`, `Views/Events/Index.cshtml`, `Details.cshtml` | `EventsHttpTests.*` + manual paging check | IMPLEMENTED · TESTED (auto) | |
| UC-002 Account, login, logout | `AccountController`, Identity in `Program.cs`, `Views/Account/*` | `AuthorizationHttpTests.Register_Login_Logout_Flow_Works`, `Anonymous_ProtectedPage_RedirectsToLoginWithReturnUrl` | IMPLEMENTED · TESTED (auto) | |
| UC-003 Register for an Event | `RegistrationsController.Register`, `RegistrationService.TryRegisterAsync`, `EventWriteLock` | `RegistrationServiceTests.*`, `AuthorizationHttpTests.Participant_RegistersThroughHttp_DuplicateIsRefused` | IMPLEMENTED · TESTED (auto) | |
| UC-004 Review/cancel own registrations | `RegistrationsController.Mine/Cancel`, `RegistrationService.CancelAsync` | `Cancel_OwnRegistration_ReleasesCapacityForAnotherParticipant`, `Cancel_AnotherParticipantsRegistration_IsNotFoundAndNothingChanges` | IMPLEMENTED · TESTED (auto) | |
| UC-005 Manage owned Events | `EventsController.Manage/Create/Edit/Publish/Cancel/Delete` | `Organizer_CreatePublishCancel_OwnedEvent`, `ForeignOrganizer_GetsNotFound_...` | IMPLEMENTED · TESTED (auto) | |
| UC-006 Registrations of owned Event | `EventsController.Registrations`, `OrganizerRegistrationViewModel` | `ForeignOrganizer_GetsNotFound_...` (foreign → 404) + manual | IMPLEMENTED · TESTED (auto) | |
| UC-007 Categories and Organizer access | `AdminCategoriesController`, `AdminUsersController` | `Administrator_CanGrantOrganizer_AndManageCategories`, `Category_NamesAreUniqueIgnoringCase` | IMPLEMENTED · TESTED (auto) | |
| UC-008 Administrative Event oversight | `AdminController.Events/CancelEvent`, `AdminEventsViewModel` | `Participant_CannotUseOrganizerOrAdministratorPages` + manual 10/25/50 paging | IMPLEMENTED · TESTED (auto) | |

## Functional requirements

| Requirement | Implementation | Verification | Status | Evidence |
| --- | --- | --- | --- | --- |
| FR-ACC-001 Account registration | `AccountController.Register` | `Register_Login_Logout_Flow_Works` | IMPLEMENTED · TESTED (auto) | |
| FR-ACC-002 Unique identity | `RequireUniqueEmail`, Identity unique index | `Register_Login_Logout_Flow_Works` (duplicate email) | IMPLEMENTED · TESTED (auto) | |
| FR-ACC-003 Login | `SignInManager.PasswordSignInAsync` | `TestHost.SignInAsync` (all HTTP tests) | IMPLEMENTED · TESTED (auto) | |
| FR-ACC-004 Generic invalid login | "Invalid login attempt." | `Register_Login_Logout_Flow_Works` | IMPLEMENTED · TESTED (auto) | |
| FR-ACC-005 Logout | `AccountController.Logout` (POST + anti-forgery) | `Register_Login_Logout_Flow_Works` | IMPLEMENTED · TESTED (auto) | |
| FR-ACC-006 Protected operations | `[Authorize]` / `[Authorize(Roles)]` | `Anonymous_ProtectedPage_...`, `Participant_CannotUse...` | IMPLEMENTED · TESTED (auto) | |
| FR-ACC-007 Return URL | `ReturnUrl` + `Url.IsLocalUrl` | `Anonymous_ProtectedPage_RedirectsToLoginWithReturnUrl` | IMPLEMENTED · TESTED (auto) | |
| FR-SRH-001 Browse upcoming | `EventsController.Index` predicate Published && Start > now | `Catalog_ShowsOnlyPublishedUpcomingEvents_InChronologicalOrder` | IMPLEMENTED · TESTED (auto) | |
| FR-SRH-002 Chronological order | `OrderBy(Start).ThenBy(Id)` | same test | IMPLEMENTED · TESTED (auto) | |
| FR-SRH-003 Details page | `EventsController.Details` | `Details_DraftIs404_CancelledIsVisibleAndMarked` | IMPLEMENTED · TESTED (auto) | |
| FR-SRH-004 Detail information | `Views/Events/Details.cshtml` | manual | IMPLEMENTED | |
| FR-SRH-005 Search title/location | `Title.Contains || Location.Contains` | `Catalog_SearchAndPaging_RetainCriteriaAndNormalizePage` | IMPLEMENTED · TESTED (auto) | |
| FR-SRH-006 Category filter | `categoryId` predicate | manual | IMPLEMENTED | |
| FR-SRH-007 No results message | `Index.cshtml` empty state | `Catalog_NoMatches_ShowsClearMessage` | IMPLEMENTED · TESTED (auto) | |
| FR-SRH-008 Cancelled visibility | Details allows Published/Cancelled; banner | `Details_DraftIs404_CancelledIsVisibleAndMarked` | IMPLEMENTED · TESTED (auto) | |
| FR-SRH-009 Pagination | `NormalizePage`, `CountAsync`, `Skip/Take`, 10/25/50, HTTP 400 | `Catalog_SearchAndPaging_...`, `Catalog_InvalidPageSize_Returns400` | IMPLEMENTED · TESTED (auto) | |
| FR-EVT-001/002/003 Create Draft | `EventsController.Create`, `EventInputModel` | `Organizer_CreatePublishCancel_OwnedEvent` | IMPLEMENTED · TESTED (auto) | |
| FR-EVT-004 Validation | Data annotations + `IValidatableObject` + Category check + DB check constraints | `Organizer_CreatePublishCancel_OwnedEvent` (end before start) | IMPLEMENTED · TESTED (auto) | |
| FR-EVT-005 Organizer list | `EventsController.Manage` | manual | IMPLEMENTED | |
| FR-EVT-006 Edit owned | `EventsController.Edit` (lock + owner + eligibility) | manual | IMPLEMENTED | |
| FR-EVT-007/008 Publish | `EventsController.Publish` | `Organizer_CreatePublishCancel_OwnedEvent` | IMPLEMENTED · TESTED (auto) | |
| FR-EVT-009/010 Cancel owned | `EventsController.Cancel` (row preserved) | `Organizer_CreatePublishCancel_OwnedEvent` | IMPLEMENTED · TESTED (auto) | |
| FR-EVT-011 Delete Draft | `EventsController.Delete` GET confirm + POST | manual | IMPLEMENTED | |
| FR-REG-001/002 Register + confirmation | `RegistrationService.TryRegisterAsync`, TempData message | `Register_PublishedFutureEventWithSpace_CreatesOneRegistration` | IMPLEMENTED · TESTED (auto) | |
| FR-REG-003 No duplicates | App check + unique index `(UserId, EventId)` | `Register_Twice_...`, `Database_UniqueIndex_RejectsDuplicateRegistrationRow` | IMPLEMENTED · TESTED (auto) | |
| FR-REG-004 Capacity | Count under `UPDLOCK, HOLDLOCK` | `Register_WhenFull_IsRefused`, `ConcurrentRequests_ForLastSeat_OnlyOneSucceeds` | IMPLEMENTED · TESTED (auto) | |
| FR-REG-005 Eligibility | Published && Start > now | `Register_IneligibleEvent_IsUnavailable` (Draft, Cancelled, past, exact start) | IMPLEMENTED · TESTED (auto) | |
| FR-REG-006 My registrations | `RegistrationsController.Mine` | `Register_Login_Logout_Flow_Works` (page access) + manual | IMPLEMENTED | |
| FR-REG-007/008 Cancel + release | `RegistrationService.CancelAsync` | `Cancel_OwnRegistration_ReleasesCapacityForAnotherParticipant` | IMPLEMENTED · TESTED (auto) | |
| FR-REG-009/010 Organizer registration list/count | `EventsController.Registrations` | manual | IMPLEMENTED | |
| FR-ADM-001 Admin access | `[Authorize(Roles = Administrator)]` | `Participant_CannotUseOrganizerOrAdministratorPages` | IMPLEMENTED · TESTED (auto) | |
| FR-ADM-002 Organizer access | `AdminUsersController.GrantOrganizer/RemoveOrganizer` | `Administrator_CanGrantOrganizer_AndManageCategories` | IMPLEMENTED · TESTED (auto) | |
| FR-ADM-003 Oversight list | `AdminController.Events` (all owners/statuses, 10/25/50, 400 on invalid size) | manual | IMPLEMENTED | |
| FR-ADM-004 Cancel any eligible | `AdminController.CancelEvent` | manual | IMPLEMENTED | |
| FR-ADM-005/006/007 Categories | `AdminCategoriesController` + CI collation unique index + FK Restrict | `Administrator_CanGrantOrganizer_AndManageCategories`, `Category_NamesAreUniqueIgnoringCase` | IMPLEMENTED · TESTED (auto) | |

## Business rules

| Rule | Where enforced | Verification | Status |
| --- | --- | --- | --- |
| BR-AUT-001..004 | `[Authorize]`, owner predicate in queries, server checks on every POST | `AuthorizationHttpTests` | IMPLEMENTED · TESTED (auto) |
| BR-EVT-001 start < end | `EventInputModel.Validate` + `CK_Events_StartBeforeEnd` | `Organizer_CreatePublishCancel_OwnedEvent` | IMPLEMENTED · TESTED (auto) |
| BR-EVT-002 publish only future | `EventsController.Publish` | manual | IMPLEMENTED |
| BR-EVT-003 capacity > 0 | `[Range]` + `CK_Events_CapacityPositive` | manual | IMPLEMENTED |
| BR-EVT-004 existing Category | `ValidateCategoryAsync` + FK | manual | IMPLEMENTED |
| BR-EVT-005 public = Published upcoming | Index predicate | `Catalog_ShowsOnlyPublished...` | IMPLEMENTED · TESTED (auto) |
| BR-EVT-006/007/010 cancel rules | `Cancel`, `CancelEvent`, `IsEditable` | `Organizer_CreatePublishCancel_OwnedEvent` | IMPLEMENTED · TESTED (auto) |
| BR-EVT-008 delete Draft without registrations | `DeleteConfirmed` | manual | IMPLEMENTED |
| BR-EVT-009 capacity ≥ registrations | `Edit` POST (locked count) | manual | IMPLEMENTED |
| BR-REG-001..006 | `RegistrationService` | `RegistrationServiceTests` | IMPLEMENTED · TESTED (auto) |
| BR-CAT-001/002 | CI collation unique index; FK Restrict + in-use check | `Category_NamesAreUniqueIgnoringCase` | IMPLEMENTED · TESTED (auto) |

## Non-functional requirements

| Requirement | Implementation | Status |
| --- | --- | --- |
| NFR-SEC-001 server authorization | Role attributes + owner predicates | IMPLEMENTED · TESTED (auto) |
| NFR-SEC-002 hashed passwords | ASP.NET Core Identity | IMPLEMENTED |
| NFR-SEC-003 CSRF | `AutoValidateAntiforgeryTokenAttribute` | IMPLEMENTED · TESTED (auto) `Post_WithoutAntiforgeryToken_IsRejected` |
| NFR-SEC-004 no secrets in Git | user secrets / App Service settings, `.gitignore` | IMPLEMENTED |
| NFR-SEC-005 safe errors | `UseExceptionHandler`, generic `Error.cshtml` | IMPLEMENTED · MANUAL (bonus demo) |
| NFR-PER-001/002 bounded queries | `CountAsync` + `Skip/Take` in SQL, index on (Status, StartDateTime) | IMPLEMENTED |
| NFR-USA-001..004 | Role-aware nav, preserved form values, confirmation pages, TempData feedback | IMPLEMENTED · MANUAL |
| NFR-ACC-001..003 | `<label for>`, keyboard links, headings, `aria-current`, skip link | IMPLEMENTED · MANUAL |
| NFR-REL-001..003 | Transactions, row locks, unique index | IMPLEMENTED · TESTED (auto) |
| NFR-COM-001/002 | Plain HTML/CSS, responsive layout | MANUAL (Chrome + Edge) |

## Acceptance criteria

| AC | Evidence source | Status |
| --- | --- | --- |
| AC-001 … AC-007 | Use-case rows above + demo video | |
| AC-008 persistence after restart/redeploy | Deployment #9 - Event ID 18 retained all observed data | PASSED (redeploy) |
| AC-009 controlled failures | 400/403/404/429/500 verified in production using Chrome DevTools | PASSED |
| AC-010 automated tests | Local: 27/27 passed; GitHub Actions Run #8 | PASSED |
| AC-011 NFRs | Automated tests and manual production verification; see NFR table | VERIFIED (partial) |
| AC-012 deployed | https://cems-campus-events.runasp.net | DEPLOYED |
| AC-013 setup docs | `README.md` - setup instructions and live links | DOCUMENTED |

## Verification and deployment evidence

Verification date: December 10, 2026.

| Verification | Environment | Result |
| --- | --- | --- |
| Automated tests | Local SQL Server | PASSED - 27/27 |
| Administrator login | Production | PASSED |
| Organizer login | Production | PASSED |
| Second Organizer login | Production | PASSED |
| Participant login | Production | PASSED |
| Event creation and publication | Production | PASSED |
| Event search | Production | PASSED |
| Category filtering | Production | PASSED |
| Pagination | Production | PASSED |
| Participant registration | Production | PASSED |
| Registration cancellation | Production | PASSED |
| Capacity restoration | Production | PASSED |
| Unauthorized administrator access | Production | PASSED - Access denied |
| Foreign organizer edit attempt | Production | PASSED - Event not found |
| CI/CD pipeline | GitHub Actions - Run #8 | PASSED |
| MonsterASP deployment | Production | DEPLOYED |
| HTTPS connection | Production | PASSED |

### Evidence links

- Live application: https://cems-campus-events.runasp.net
- Repository: https://github.com/diegoespinal777/cems-campus-events
- CI/CD execution: https://github.com/diegoespinal777/cems-campus-events/actions/runs/48546556488

- Automatic deployment and data persistence: https://github.com/diegoespinal777/cems-campus-events/actions/runs/48595153172


## Additional production verification

Verification date: December 10, 2026.
Environment: MonsterASP - Production.

| Verification | Result |
| --- | --- |
| Organizer event editing | PASSED |
| Draft event deletion | PASSED - Draft Deletion Test |
| Organizer event cancellation | PASSED - Intro to Git and GitHub |
| Category deletion | PASSED - Engineering and Innovation |
| Grant Organizer role | PASSED |
| Remove Organizer role | PASSED |
| Role changes after signing in again | PASSED |
| Revoked Organizer access | PASSED - Access denied |
| Administrative event oversight | PASSED |
| Administrative event cancellation | PASSED - Poetry Open Mic |
| Administrative pagination (10 and 25) | PASSED |
| Invalid page size | PASSED - HTTP 400 |
| Unauthorized administrative access | PASSED - HTTP 403 |
| Login rate limiting | PASSED - HTTP 429 |
| Simulated unexpected exception | PASSED - HTTP 500 |
| Generic error message and correlation ID | PASSED |
| No stack trace exposed on error page | PASSED |
| Diagnostic fault endpoint disabled after testing | CONFIRMED |
| Last available seat registration | PASSED |
| Second participant rejected when full | PASSED |
| Capacity restored after cancellation | PASSED |
| Second participant registered after capacity release | PASSED |
| Capacity test cleanup | COMPLETED - user confirmed cancellation |

### Capacity verification

Event ID 5 - Last Seat Workshop.

Two independent browser sessions attempted to register
for an event with a capacity of one. The first participant
registered successfully and the second was rejected.
After cancellation, the second participant registered
successfully. Capacity was not exceeded.

This was a manual browser test. Strictly simultaneous
request execution was not independently verified.

### Additional deployment evidence

- GitHub Actions Run #10:
  https://github.com/diegoespinal777/cems-campus-events/actions/runs/48597468667
- Automatic CI/CD deployment: PASSED.
- Production diagnostic fault endpoint restored to false.

- HTTP 404: Nonexistent event ID 999999 returned a controlled Not Found page. Verified using Chrome DevTools Network. PASSED.

- Browser compatibility: Chrome and Edge verified. PASSED.
- Responsive layout: 400px viewport verified. PASSED.
- Accessibility: semantic HTML and keyboard skip link verified. PASSED.
