# ls-cleanse-api

The Cleanse back-end. Cleanse supports the manual migration of livestock holding data from CTS to
SAM: a rules engine runs overnight, compares holding data between the two systems and records each
discrepancy as an issue, and caseworkers triage those issues in the Cleanse front-end,
[ls-cleanse-ui](https://github.com/DEFRA/ls-cleanse-ui).

This service provides:

- the rules engine and its nightly schedule;
- the REST API the front-end uses to search and triage issues;
- the data: issues, their triage state, case history and an append-only audit trail, in
  PostgreSQL.

It is an ASP.NET Core minimal API on .NET 10, built from the CDP .NET backend template, and runs on
DEFRA's Core Delivery Platform (CDP) against Aurora PostgreSQL.

- [What it does](#what-it-does)
  - [Rules](#rules)
- [API](#api)
- [Requirements](#requirements)
- [Running locally](#running-locally)
- [Configuration](#configuration)
- [Database migrations](#database-migrations)
- [Testing](#testing)
- [Operational notes](#operational-notes)
- [Licence](#licence)

## What it does

Each issue has two independent statuses:

| Status           | Set by           | Values                                                   |
| ---------------- | ---------------- | -------------------------------------------------------- |
| `IssueStatus`    | the rules engine | `Active`, `Inactive`                                     |
| `WorkflowStatus` | caseworkers      | `Todo`, `Suppressed`, `Resolved`, `Nonactionable`, and the retired `InProgress` |

`Nonactionable` is shown as "Can't resolve". It replaced `Ignored`, and the `0010` changelog turns
existing Ignored issues into it. The two outcomes take a reason from an admin-maintained list:
optional for `Resolved`, required for `Nonactionable`.

`InProgress` is retired. Nothing can move an issue to it, SPOL's "In progress" is imported as To
do, and when the service starts it moves any issue still In progress to To do, auditing each move.
The audit trail keeps the old entries, and the MI dashboard counts them as To do.

An issue is identified by the rule and the holding (CPH) it concerns, so the same discrepancy
detected again on a later night updates the same record: its notes, workflow status and history
are kept. When a run completes, issues in the group that the run did not detect again are set to
`Inactive`, again without changing their workflow status.

An issue can also be raised from SPOL, when an item open there matches no issue (`spolExclusive`).
The rules never update or sweep it, even if they find the same anomaly, so it stays open until
someone closes it in Cleanse.

Caseworkers work a holding (a CPH within a rule group) as a unit. The holding owns the assignee,
notes, recorded actions and whether its keeper is assisted digital; its status is worked out from
its active issues whenever it is read:

| Holding status | When                                                  |
| -------------- | ----------------------------------------------------- |
| `todo`         | An active issue is To do.                             |
| `suppressed`   | No active issue is open, and at least one is suppressed. |
| `closed`       | No active issue is open or suppressed.                |

An active issue still In progress makes its holding `in-progress`, until the start-up sweep has
moved it to To do.

Every change to an issue is recorded in an append-only audit trail with before and after values,
and so is every change to a holding's assignee and assisted digital flag, to the admin lists and to
the settings. Case work recorded before holdings existed — comments, letters sent, phone calls — is
kept as issue history and shown on the holding. An issue can be suppressed until a date; a
maintenance sweep returns lapsed suppressions to the queue.

Some issues come from a passing mismatch between CTS and SAM that clears itself within days. A
search can ask to leave out issues raised fewer than `minimumIssueAgeDays` days ago (an admin
setting, 14 by default), and those the rules closed before they reached that age, so that
caseworkers only see issues that have lasted. An issue raised from SPOL is never left out: SPOL had
it open already.

### Rules

The service ships one rule group, `cts-sam`:

| Rule | Error code                                                  | Fires when                                                                                                             |
| ---- | ----------------------------------------------------------- | ---------------------------------------------------------------------------------------------------------------------- |
| `2`  | `02` `CTS-CPH-missing-in-Sam`                               | A CTS open location's CPH is absent from the SAM `Holding` dataset.                                                    |
| `1`  | `01` `No-cattle-unit-in-Sam`                                | The SAM holding records no animal species code of `BSN`, `CTT` or `BFF`.                                               |
| `3`  | `03` `Holding-name-mismatch-in-Sam`                         | The SAM holding's `FeatureName` is missing, a placeholder, or does not identify the same place as the CTS location name. |
| `10` | `10` `Inconsistent-correspondence-addresses-in-CTS-and-Sam` | No SAM CPH holder's correspondence postcode is the postcode CTS sends correspondence to.                               |
| `4`  | `04` `No-email-address-in-CTS-or-Sam`                       | No CTS keeper, correspondence or contact party, nor the location itself, has an email, and no SAM holder or owner does. |
| `5`  | `05` `No-telephone-number-in-CTS-or-Sam`                    | CTS has no telephone or mobile number for its keeper, location, correspondence or contact, and no SAM holder has one.  |
| `6`  | `06` `Inconsistent-email-addresses-in-CTS-and-Sam`          | CTS and SAM holders both have emails, but the CTS keeper's is not among the holders' or, with no keeper email, no CTS email is. |
| `12` | `12` `Email-address-in-CTS-missing-in-Sam`                  | CTS has a keeper, correspondence, contact or location email, and no SAM holder has any email.                          |
| `9`  | `09` `Inconsistent-telephone-numbers-in-CTS-and-Sam`        | CTS and SAM holders both have landlines (or mobiles), but some CTS number of that type is not among the holders'.      |
| `11` | `11` `Telephone-number-in-CTS-missing-in-Sam`               | CTS has a landline (or mobile), and no SAM holder has any number of that type.                                         |

Each issue carries the rule number, error code and description, and the supporting CTS and SAM
fields. Rule 4's and rule 5's issues carry only the SAM holding, never anyone's contact details.
Rules 6, 9, 11 and 12 carry the emails or numbers they compared, because those are the discrepancy.
Rules 6 and 9 also say whether SAM holds any of the CTS values compared (`samHoldsSomeCtsEmails`,
`samHoldsSomeCtsNumbers`), so that the issues where it holds none can be worked first.

Rules 6 and 12 compare emails ignoring letter case, and take each address in a field that holds
several on its own. Rule 6 requires SAM to hold the CTS keeper's email; where CTS has no keeper
email, any one of its emails is enough. Rules 9 and 11 read numbers in national form, ignoring
formatting, and ignore values that are not real UK numbers. A `07` number is a mobile and a `01`,
`02` or `03` number a landline, wherever either system files it; any other number takes the type
of the field it is in.
Per type, rule 11 flags a type the SAM holders lack entirely and rule 9 one
they hold different numbers of, so no type is flagged by both. These rules read every SAM email
and number from `PartyContact`. A snapshot from before Data Bridge 0.502.0 has no `PartyContact`,
so only each party's first email, telephone and mobile are read, the run logs a warning, and rules
6 and 9 overstate.

Two admin settings change what the email rules count. `rule04IncludeSamKeepers` adds SAM keepers'
emails to rule 4's, and is off until an admin turns it on. `rule04IncludeCtsLocationEmail` decides
whether rules 4, 6 and 12 count the CTS location's own email, and is on until an admin turns it
off; the one setting serves all three so that they still divide the CPHs without overlap. A run
reads the settings once, when it starts, so a change applies from the next run, which closes or
reopens the issues it accounts for.

A run starts every day at `Rules:DailyRunAtUtc` (01:00 UTC by default) and can be started on demand
with `POST /v1/runs/trigger`. Only one run per group is in flight at a time; if the service is
running as several instances, one of them starts the run and the others skip it. A run that stops
reporting progress for `Rules:StaleAfter` is abandoned so that it cannot block the next one.

## API

Everything lives under `/v1` and requires authentication; `GET /health` and `GET /v1/openapi.json`
are anonymous. The generated OpenAPI document is checked in at
[artifacts/openapi/Cleanse.json](artifacts/openapi/Cleanse.json).

Two authentication schemes are supported:

- **CDP service-to-service JWT** — used in CDP. The front-end presents an AWS STS web identity token,
  validated against the platform's JWKS and restricted to the service names in
  `Auth:Jwt:AllowedServiceNames`.
- **API key** — header `x-cleanse-api-key`, for local development. Enabled only when
  `Auth:ApiKey:Key` is set.

### Issues

| Method   | Route                             | Purpose                                                                                                        |
| -------- | --------------------------------- | -------------------------------------------------------------------------------------------------------------- |
| `GET`    | `/v1/issues`                      | Search and page. Filter by group, rule, run, status, workflow status, the holding's assignee, date ranges and a search term. `assistedDigital=only` keeps issues whose holding is assisted digital, and `assistedDigital=exclude` the rest. `spolExclusive=true` keeps the issues raised from SPOL, and `spolExclusive=false` those the rules raised. `applyMinimumAge=true` leaves out issues younger than the minimum issue age. |
| `GET`    | `/v1/issues/by-cph`               | The same search, grouped by CPH. Pages count CPHs, newest activity first, each carrying all its issues and its holding's status and assignee. |
| `GET`    | `/v1/issues/{id}`                 | Fetch one issue.                                                                                               |
| `PUT`    | `/v1/issues/{id}/notes`           | Replace the notes.                                                                                             |
| `PUT`    | `/v1/issues/{id}/workflow-status` | Change the workflow status, with a `reasonId` for an outcome.                                                  |
| `PUT`    | `/v1/issues/{id}/suppression`     | Suppress until a date.                                                                                         |
| `DELETE` | `/v1/issues/{id}/suppression`     | Lift a suppression early.                                                                                      |
| `GET`    | `/v1/issues/{id}/audit`           | The issue's audit trail.                                                                                       |
| `GET`    | `/v1/issues/{id}/history`         | The issue's case history.                                                                                      |
| `POST`   | `/v1/issues/{id}/history`         | Record a case action.                                                                                          |

Updates take an `expectedVersion` and return `409 Conflict` if the issue has changed since it was
read.

### Holdings

A CPH contains slashes, so it is passed in the query string or the body, never the path.

| Method | Route                          | Purpose                                                                                                   |
| ------ | ------------------------------ | --------------------------------------------------------------------------------------------------------- |
| `GET`  | `/v1/holdings?groupId&cph`     | Every issue at the CPH, open first, with the holding's status, assignee, assisted digital flag, notes and history. |
| `PUT`  | `/v1/holdings/assignee`        | Assign the holding to a known user, or unassign it. Someone who can't be assigned holdings is refused, unless the holding is already theirs. |
| `PUT`  | `/v1/holdings/assisted-digital` | Say whether the holding's keeper is assisted digital, at the `expectedVersion` that was read.            |
| `POST` | `/v1/holdings/notes`           | Add a note. Notes are never edited or removed.                                                           |
| `POST` | `/v1/holdings/actions`         | Record one or more actions, of types from the `action-types` list, with an optional note.               |
| `POST` | `/v1/holdings/workflow-status` | Give several of the holding's issues one new status, all or none, with a reason, end date and note as needed. |

Any change made in Cleanse to a holding or to one of its issues locks the holding against SPOL
imports (`spolLockedAtUtc`): a status, suppression, note, priority or case action, an assignee or
the assisted digital flag. Locking moves the holding's version on once.

The front-end acts for a signed-in person, and names them in the `x-cleanse-user-id` header so the
audit trail, notes and actions show the person rather than the service. Only callers allowed to use
the user directory may send it, and only with the id of a known user: otherwise the request fails
with `403` or `400`. Without it, changes are recorded against the calling service.

### Lists

The admin-maintained lists are `action-types`, `resolved-reasons`, `cant-resolve-reasons` and
`action-categories`. Entries are added and switched on or off, never renamed or deleted, and a reset
keeps them. An action type may sit in an action category, such as Email, and its name need only be
unique there, so "SAM record correct - NFA" can be in several. Recorded actions are named with their
category, as "Email: SAM record correct - NFA", in a holding's history and on the MI dashboard.

| Method | Route                            | Purpose                                                             |
| ------ | -------------------------------- | ------------------------------------------------------------------- |
| `GET`  | `/v1/lists/{list}`               | Every entry, ordered by name. `activeOnly=true` leaves out those switched off, and action types whose category is switched off. |
| `POST` | `/v1/lists/{list}`               | Add an entry, an action type with an optional `categoryId`. `409` if the list, or the category, already has that name. |
| `PUT`  | `/v1/lists/{list}/{id}/active`   | Switch an entry on or off.                                          |
| `PUT`  | `/v1/lists/action-types/{id}/category` | Move an action type to a category that is switched on, or out of one with `null`. |

Only the front-end may change the lists; it decides who is an admin.

### Settings

| Method | Route          | Purpose                                                                                   |
| ------ | -------------- | ----------------------------------------------------------------------------------------- |
| `GET`  | `/v1/settings` | The service-wide settings. `minimumIssueAgeDays` is 14 until an admin changes it; `rule04IncludeSamKeepers` is `false` and `rule04IncludeCtsLocationEmail` is `true`. |
| `PUT`  | `/v1/settings` | Change them. `minimumIssueAgeDays` must be a whole number from 0, which lists every issue, to 365. A rule 4 switch left out keeps its value. |

Only the front-end may change the settings, and a reset keeps them. Each change is audited under
the setting's own name.

### SPOL datasets and imports

SPOL's triage state and assignees arrive through datasets. An admin creates a dataset, and
ls-cleanse-spol-connector loads the exported list into it a page at a time, through the front-end,
with the dataset's key. Processing a Ready dataset starts an import job, which applies its rows in
the background.

| Method   | Route                           | Purpose                                                                                                   |
| -------- | ------------------------------- | --------------------------------------------------------------------------------------------------------- |
| `POST`   | `/v1/datasets`                  | Create an Empty dataset. The response is the only place its key appears.                                  |
| `GET`    | `/v1/datasets`                  | Datasets, newest first, with their status, row count and last processing.                                 |
| `GET`    | `/v1/datasets/{id}`             | One dataset. With `x-dataset-key`, an unknown dataset and a wrong key both get `401`.                     |
| `POST`   | `/v1/datasets/{id}`             | Store one page of a load, with `x-dataset-key`. See below.                                                |
| `PUT`    | `/v1/datasets/{id}/name`        | Rename it, at the `expectedVersion` that was read.                                                        |
| `DELETE` | `/v1/datasets/{id}`             | Delete it with its rows. Its import jobs and their reports stay. `409` while it is being processed.       |
| `POST`   | `/v1/datasets/{id}/process`     | Start an import job for a group. `409` unless the dataset is Ready, or while the group has an import running. |
| `GET`    | `/v1/imports`                   | Import jobs, newest first. Filter by `groupId` or `datasetId`.                                            |
| `GET`    | `/v1/imports/{id}`              | A job's status, progress and counts, including the users it added and the issues it raised, and its `statistics` (see below). |
| `GET`    | `/v1/imports/{id}/rejections`   | Its report: items it could not apply or did not apply, and warnings, by SharePoint item ID.               |

A page is `{ "loadId", "page", "pageCount", "totalRows", "rows" }`, each row one list item with all
48 columns, as the connector writes them. The first page of a new `loadId` replaces the dataset's
rows, and pages from an older load are then refused with `409`. Rows are stored by `itemId`, so a
page sent twice changes nothing, and the dataset is Ready once its rows reach `totalRows`. A page
holds 1 to 500 rows and a dataset up to 200,000. An unknown property, a date without an offset or a
value over 64,000 characters refuses the whole page with a `400` that names the item and property.
Nothing can be loaded while the dataset is being processed.

Processing first adds everyone in Assigned to who has an email address and is not yet a user, named
as SharePoint names them. It then applies the items a holding at a time, and running it again
changes nothing:

| Item                                   | Has an issue                                                       | Has none                                   |
| -------------------------------------- | ------------------------------------------------------------------ | ------------------------------------------ |
| New or In progress                     | The issue is To do. One the rules no longer find stays inactive (`noLongerFound`). | An issue is raised from SPOL (`issuesCreated`). |
| Completed                              | The issue is Resolved.                                             | Ignored, and counted (`closedUnmatched`).  |
| Unable to action                       | The issue is Can't resolve.                                        | Ignored, and counted (`closedUnmatched`).  |

An issue also takes the item's SPOL notes, priority and date received. One raised from SPOL is for
the item's rule and CPH, under the id the rules would give it, with SPOL's contact details as its
context. An item whose status Cleanse does not know (`unknown_status`), or whose CPH is not a CPH
(`invalid_row`), raises nothing. Each holding takes its assignee, matched by email and then by
name, and is assisted digital if any of its items says so (`assisted_digital_conflict` when they
disagree). A holding SPOL gives to someone who can't be assigned holdings is left unassigned, with a
warning.

The contact dates become actions at the holding: 1st, 2nd and 3rd Contact Date are Phone call, and
Letter/email sent is Letter sent. There is one of each a UK day at a holding, credited to the person
SPOL had the item with, and the import adds either action type if the list lacks it. Processing
again replaces a holding's SPOL actions, so a date taken out of SPOL goes too.

A holding locked by a change in Cleanse keeps that change: the import changes nothing about the
holding or its issues, and reports what SPOL has that it did not apply (`holding_locked`, counted in
`locked`). Its SPOL actions are still added, and never removed. Only the front-end may call these
endpoints. Datasets hold keepers' contact details, so delete one once it has been processed. A
reset keeps datasets, and deletes their import jobs.

A job's `statistics` say what it did in full, and fill in as it runs:

- `statuses`: for each status as SPOL writes it, the Cleanse status it maps to (none for a status
  Cleanse does not know) and what became of its items: applied to an issue (and how many of those
  changed the issue's status), not applied because the holding was changed in Cleanse, raised as
  an issue, ignored, or not applied at all. Duplicates are collapsed first.
- `statusChanges`: the issues whose status changed, by the status before and after.
  `issuesOtherwiseChanged` took only new notes, priority, date received or details, and
  `issuesUnchanged` nothing at all.
- `spolIssuesMatched`: items matching an issue an earlier import raised from SPOL, and
  `spolIssuesAtEnd`: the issues raised from SPOL the group had when the import finished.
- `holdings`, `holdingsLocked`, `assigneesChanged`, and how many holdings SPOL says are assisted
  digital or not, and how many the import changed.
- `peopleNamed`: the people Assigned to names by email address, users or not.
- `actionTypesAdded` (only the first import adds Phone call and Letter sent), `actions` by type,
  and of those `actionsAdded` for the first time, with `actionsRemoved` because their date has
  gone from SPOL.
- `reports`: the report's entries by reason. The report keeps only the first
  `Imports:MaxRejectionsRecorded` (1,000) of each warning found before any item is applied, such
  as suspect dates; these counts include the rest.

A job from before `statistics` were kept has none.

### Runs and rules

| Method | Route                           | Purpose                                                                                        |
| ------ | ------------------------------- | ---------------------------------------------------------------------------------------------- |
| `POST` | `/v1/runs/trigger`              | Start the rules engine. Returns `202` with the run id; `409` if a run is already in progress. |
| `GET`  | `/v1/runs`                      | Run history, newest first. Filter by `groupId` and `state`.                                    |
| `GET`  | `/v1/runs/{runId}`              | A run, with its counters and progress.                                                         |
| `POST` | `/v1/runs/{runId}/cancel`       | Ask a running run to stop.                                                                     |
| `GET`  | `/v1/runs/{runId}/audit`        | The run's lifecycle events.                                                                    |
| `GET`  | `/v1/rules`                     | The rules, in execution order.                                                                 |
| `GET`  | `/v1/groups`                    | The rule groups.                                                                               |
| `GET`  | `/v1/groups/{groupId}/summary`  | Issue counts by status.                                                                        |
| `GET`  | `/v1/groups/{groupId}/runs/latest` | The most recent run for a group.                                                            |

The API also exposes the run lifecycle used by the rules engine (`POST /v1/runs`,
`/v1/runs/{runId}/detections`, `/complete` and `/abandon`) and
`POST /v1/maintenance/expire-suppressions`, which sweeps lapsed suppressions.

### MI dashboard

The figures for the front-end's MI dashboard. They are read from a summary of the issues' history
that a background refresh keeps up to date, so a request never replays the history itself.

| Method | Route                              | Purpose                                                                                     |
| ------ | ---------------------------------- | ------------------------------------------------------------------------------------------- |
| `GET`  | `/v1/groups/{groupId}/mi/work`     | Work done in Cleanse over a period: outcomes, actions and notes, by person, type, reason and rule. |
| `GET`  | `/v1/groups/{groupId}/mi/backlog`  | How the issues, or with `unit=holdings` the holdings, stood over a period, whoever changed them. |
| `GET`  | `/v1/groups/{groupId}/mi/status`   | When the figures were last brought up to date, where the history and the actions start, and whether a rebuild is under way. |
| `POST` | `/v1/groups/{groupId}/mi/rebuild`  | Rebuild the figures from the history, in the background. Returns `202` at once.             |

`from` and `to` are UK dates (`yyyy-MM-dd`), both included, and default to the last 7 days, cut to
where the history starts; for work, to where the history or the actions start, whichever is
earlier. `interval` is `day`, `week` (from Monday) or `month`. Work also takes
`ruleId` and `userId`; the backlog takes `ruleId` (issues only) and `unit`. Anything invalid, or more
than 400 points, is a `400` that says why, and a group other than the configured one is a `404`.
Only changes people made in Cleanse count as work: changes from the rules, SPOL and suppressions
ending are not anyone's work, though they move the backlog. The exception is the actions an import
records from SPOL's contact dates: they count, on the day they were made, for the person they are
credited to (`activityFromUtc` is the earliest), but not as holdings worked. The work figures name
people, so only the front-end may read them or ask for a rebuild. A holding is stalled when it is
To do and assigned, and nothing has been recorded against it for 14 days, counted from when it was
assigned or opened if that was later.

Every refresh rebuilds the whole summary in Cleanse.Core, the same way in every store, when a cheap
fingerprint of the history has changed, and at least once a day. The summary is replaced in one
transaction, so the dashboard shows the old figures until the new ones are complete, and a
PostgreSQL advisory lock keeps two instances from writing at once. A reset deletes the summary with
everything else.

### Users and diagnostics

| Method | Route                | Purpose                                                                                      |
| ------ | -------------------- | -------------------------------------------------------------------------------------------- |
| `POST` | `/v1/users/logins`   | Record that someone has signed in to the front-end. A first sign-in claims the user added for their email address. |
| `POST` | `/v1/users`          | Add people by email address before they sign in, so holdings can be assigned to them.    |
| `GET`  | `/v1/users`          | Everyone Cleanse knows about, signed in or not, paged and ordered by name, with whether holdings can be assigned to them. |
| `PUT`  | `/v1/users/{id}/assignable` | Say whether holdings can be assigned to someone, `{ "isAssignable": false }` for an admin who does no casework. Audited. |
| `GET`  | `/v1/diagnostics`    | Dependency checks, issue counts and build information, for the front-end's status page.      |

Everyone can be assigned holdings until an admin says otherwise, and signing in never changes it.
Switching it off changes nothing else: what someone may do is decided by their Entra role, and
holdings already theirs stay so until someone reassigns them.

## Requirements

- The .NET 10 SDK.
- Docker, to run PostgreSQL locally and for the PostgreSQL tests.

## Running locally

Run the service directly:

```bash
dotnet run --project Cleanse --launch-profile Cleanse
```

or, on Windows, `./dev-up.ps1`. The service listens on <http://localhost:8085> with the
`Development` settings: a local embedded database, JWT authentication off and the API key
`local-development-key`.

```bash
curl http://localhost:8085/health
curl -H 'x-cleanse-api-key: local-development-key' http://localhost:8085/v1/issues
```

To run the service as it is deployed — the production configuration, PostgreSQL with the schema
applied by Liquibase, and a local S3 emulator — use the Docker stack:

```powershell
./dev-docker-up.ps1            # build, start, wait for health checks and check the API answers
./dev-docker-up.ps1 -NoBuild   # restart without rebuilding the image
./dev-docker-up.ps1 -Follow    # then follow the service's logs
./dev-docker-up.ps1 -Down      # stop; add -Reset to delete the database as well
```

| Service     | Purpose                                                                                           |
| ----------- | ------------------------------------------------------------------------------------------------- |
| `postgres`  | PostgreSQL on `localhost:5432`, with the owner role `ls_cleanse_api_ddl` and service role `ls_cleanse_api`. |
| `liquibase` | Applies `changelog/` as `ls_cleanse_api_ddl`, then exits.                                         |
| `floci`     | A local S3 emulator on `localhost:4566`.                                                          |
| `cleanse`   | This service, on `http://localhost:8085`, with the API key `local-development-key`.               |

The database is kept in a Docker volume between restarts. Plain
`docker compose up --build -d --wait` works too. To move the host ports, set `CLEANSE_PORT`,
`CLEANSE_POSTGRES_PORT` and `CLEANSE_FLOCI_PORT`.

## Configuration

Standard ASP.NET Core configuration: `appsettings.json`, then environment-specific overrides, then
environment variables with `__` for nesting (for example `Storage__Postgres__Host`). In CDP,
non-secret values live in `DEFRA/cdp-app-config` and secrets are set in the CDP Portal.
[scripts/generate-secrets.ps1](scripts/generate-secrets.ps1) generates the secrets this service and
`ls-cleanse-ui` need for an environment.

### Authentication settings (`Auth`)

| Key                       | Default               | Meaning                                                       |
| ------------------------- | --------------------- | ------------------------------------------------------------- |
| `ApiKey:Key`              | _(unset)_             | Shared secret for the `x-cleanse-api-key` header.             |
| `Jwt:Enabled`             | `false`               | Accept CDP service-to-service tokens. Enabled per environment. |
| `Jwt:Audience`            | `ls-cleanse-api`      | Must match the audience the front-end requests.               |
| `Jwt:Issuer`              | from `CDP_JWT_ISSUER` | Injected by CDP.                                              |
| `Jwt:MetadataAddress`     | from `CDP_JWT_OIDC_URL` | Injected by CDP.                                            |
| `Jwt:AllowedServiceNames` | `["ls-cleanse-ui"]`   | Services allowed to call this API.                            |

### Storage settings (`Storage`)

| Key                                               | Default                                                   | Meaning                                              |
| ------------------------------------------------- | --------------------------------------------------------- | ---------------------------------------------------- |
| `Provider`                                        | `Postgres`                                                | Deployed environments use PostgreSQL.                |
| `Postgres:Host` / `Port` / `Database` / `Username` | `localhost` / `5432` / `ls_cleanse_api` / `ls_cleanse_api` | Writer endpoint and service user.                   |
| `Postgres:UseIamAuthentication`                   | `true`                                                    | Connect with a short-lived IAM token.                |
| `Postgres:LocalPassword`                          | _(unset)_                                                 | Local development only, when IAM authentication is off. |
| `Postgres:Region`                                 | `eu-west-2`                                               |                                                      |
| `Postgres:ConnectionTimeoutSeconds`               | `30`                                                      |                                                      |
| `Postgres:CommandTimeoutSeconds`                  | `60`                                                      |                                                      |
| `Postgres:MaxPoolSize`                            | `20`                                                      |                                                      |

### Rules settings (`Rules`)

| Key             | Default    | Meaning                                                       |
| --------------- | ---------- | ------------------------------------------------------------- |
| `Enabled`       | `false`    | Start the nightly schedule. Enabled per environment.          |
| `GroupId`       | `cts-sam`  | The rule group runs are scoped to.                            |
| `DailyRunAtUtc` | `01:00:00` | Time of day, in UTC.                                          |
| `BatchSize`     | `500`      | Records evaluated between writes.                             |
| `StaleAfter`    | `00:15:00` | A run that reports no progress for this long is abandoned.    |

### MI dashboard settings (`Mi`)

| Key             | Default    | Meaning                                                                                  |
| --------------- | ---------- | ---------------------------------------------------------------------------------------- |
| `Enabled`       | `true`     | Refresh the dashboard's figures in this instance. Off, the dashboard shows what is there and a rebuild gets `503`. |
| `CheckInterval` | `00:02:00` | How often to check for changes and rebuild if there are any. The figures are at most this, plus a rebuild, behind. |
| `StartupDelay`  | `00:00:30` | How long after startup the first check waits, unless a rebuild is asked for first.       |

### API settings (`Api`)

| Key                       | Default    | Meaning                                                |
| ------------------------- | ---------- | ------------------------------------------------------ |
| `MaxDetectionsPerRequest` | `1000`     | Detections accepted per batch.                         |
| `RequestTimeoutSeconds`   | `25`       | Requests running longer than this return `504`.        |
| `MaxRequestBodyBytes`     | `10485760` | 10 MB.                                                 |

## Database migrations

The schema is applied by Liquibase from [changelog/db.changelog.xml](changelog/db.changelog.xml),
which CDP runs as the `ls_cleanse_api_ddl` user via _Portal → Apply Changelog_. The running
service connects as `ls_cleanse_api`, has no DDL rights and never migrates the database itself.

The SQL is generated from EF Core migrations rather than hand-written:

```bash
dotnet dotnet-ef migrations add <Name> --project Cleanse.Storage.Postgres --output-dir Schema/Migrations
dotnet dotnet-ef migrations script --idempotent --project Cleanse.Storage.Postgres \
    --output changelog/sql/<nnnn>_<name>.sql
```

To change the schema, add a new migration and a new changeset. Published changesets are never
edited.

## Testing

```bash
dotnet test
```

Tests are xUnit. The domain, API and rules are tested against real implementations; the storage
suites run the same conformance tests against each provider. The PostgreSQL suite starts a
container with Testcontainers, so Docker must be running; without Docker it is skipped, except in
CI (`CI=true`) or when `CLEANSE_REQUIRE_DOCKER=true`, where it fails instead.

The pull-request workflow runs `dotnet test`, and a separate workflow applies the Liquibase
changelog to a fresh database to check that it applies cleanly and matches the EF Core model.

## Operational notes

- `GET /health` is the platform health check.
- Logs are written to stdout as JSON in Elastic Common Schema format, for CDP's OpenSearch.
- Outbound HTTP goes through the CDP proxy.
- The container listens on port `8085`.

## Licence

THIS INFORMATION IS LICENSED UNDER THE CONDITIONS OF THE OPEN GOVERNMENT LICENCE found at:

<http://www.nationalarchives.gov.uk/doc/open-government-licence/version/3>

The following attribution statement MUST be cited in your products and applications when using this
information.

> Contains public sector information licensed under the Open Government license v3

### About the licence

The Open Government Licence (OGL) was developed by the Controller of Her Majesty's Stationery Office
(HMSO) to enable information providers in the public sector to license the use and re-use of their
information under a common open licence.

It is designed to encourage use and re-use of information freely and flexibly, with only a few
conditions.
