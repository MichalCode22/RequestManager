<div dir="rtl">

# מערכת לניהול פניות (Request Management System)

מערכת Full Stack לניהול פניות המתקבלות מארגונים ומעסיקים: איתור, סינון, מיון, דפדוף, עדכון סטטוס (בודד ומרובה), היסטוריית שינויים ונתונים מסכמים. הפתרון בנוי לעבודה של מספר משתמשים במקביל מעל 100,000 פניות.

## תוכן עניינים

1. [טכנולוגיות וגרסאות](#1-טכנולוגיות-וגרסאות)
2. [הוראות הפעלה](#2-הוראות-הפעלה)
3. [מבנה הפתרון](#3-מבנה-הפתרון)
4. [חוזה ה-API](#4-חוזה-ה-api)
5. [בסיס הנתונים והאינדקסים](#5-בסיס-הנתונים-והאינדקסים)
6. [עדכון סטטוס, Concurrency והיסטוריה](#6-עדכון-סטטוס-concurrency-והיסטוריה)
7. [עדכון מרובה (Bulk)](#7-עדכון-מרובה-bulk)
8. [Cache ו-Invalidation](#8-cache-ו-invalidation)
9. [צד לקוח (Angular)](#9-צד-לקוח-angular)
10. [ביצועים](#10-ביצועים)
11. [בדיקות אוטומטיות](#11-בדיקות-אוטומטיות)
12. [החלטות טכנולוגיות משמעותיות](#12-החלטות-טכנולוגיות-משמעותיות)
13. [מגבלה ידועה ושיפור עתידי](#13-מגבלה-ידועה-ושיפור-עתידי)
14. [שימוש בכלי AI](#14-שימוש-בכלי-ai)
15. [תכנון עבודה וחלוקה למשימות](#15-תכנון-עבודה-וחלוקה-למשימות)
16. [מיפוי דרישות המבדק למימוש](#16-מיפוי-דרישות-המבדק-למימוש)

---

## 1. טכנולוגיות וגרסאות

| רכיב | טכנולוגיה | גרסה |
|---|---|---|
| Backend | ASP.NET Core Web API (Controllers), target framework `net10.0` | .NET SDK 10.0.401 |
| ORM | Entity Framework Core | 10.0.15 |
| בסיס נתונים | SQL Server Express | 2025 RTM, 17.0.1000.7 |
| בדיקות Backend | xUnit, WebApplicationFactory, Test SDK, runner, coverlet | xUnit 2.9.3; WebApplicationFactory 10.0.15; Test SDK 17.14.1; runner 3.1.4; coverlet 6.0.4 |
| Frontend | Angular, CLI, RxJS, TypeScript | Angular 22.3.2; CLI 22.3.0; RxJS 7.8.2; TypeScript 6.0.3 |
| כלי | Node.js / npm | Node.js 24.15.0 / npm 11.12.1 |

---

## 2. הוראות הפעלה

### דרישות מקדימות

- .NET SDK 10
- SQL Server Express הפועל על `.\SQLEXPRESS`
- Node.js ו-npm
- Angular CLI מותקן כחלק מתלויות הפרויקט

### הגדרת חיבור למסד הנתונים

מחרוזת החיבור נמצאת ב-`src/Api/appsettings.json` תחת השם `Default`:

```
Server=.\SQLEXPRESS;Database=RequestManager;Trusted_Connection=True;TrustServerCertificate=True
```

### יצירת נתוני בדיקה (לפחות 100,000 רשומות, ניתן להרצה חוזרת)

```powershell
dotnet run --project src/Api -- seed --count 100000 --reset
```

ללא איפוס:

```powershell
dotnet run --project src/Api -- seed --count 100000
```

- הפקודה מחילה את ה-migrations אוטומטית.
- `--reset` מוחק קודם את כל הפניות והיסטוריית הסטטוסים במסד הנתונים ומזריק אותן מחדש.
- ללא `--reset`: אם כבר קיימים נתונים, לא נעשה דבר (אין כפילויות).
- בחירות הנתונים משתמשות ב-Random Seed קבוע; התאריכים נגזרים מזמן ההרצה ולכן הנתונים אינם זהים בכל הרצה.
- הכנסה מהירה בעזרת `SqlBulkCopy`.

### הרצת השרת

```powershell
dotnet run --project src/Api --launch-profile https
```

- כתובת ה-API: `https://localhost:7198`
- כתובת HTTP נוספת: `http://localhost:5264`
- ממשק Swagger אינו מוגדר. מסמך OpenAPI (בסביבת Development): `https://localhost:7198/openapi/v1.json`

### הרצת הלקוח

```powershell
Set-Location client
npm install
npm start
```

פתיחה בדפדפן: `http://localhost:4200`. כתובת ה-API מוגדרת ב-`client/src/environments/environment.ts`.

### הרצת הבדיקות

```powershell
dotnet test
```

```powershell
Set-Location client
npm exec -- ng test --watch=false
```

בדיקות האינטגרציה יוצרות מסד נתונים זמני בשם `RequestManagerTests_<guid>` על `.\SQLEXPRESS`, מחילות עליו migrations ומוחקות אותו בסיום. אין צורך ב-Docker.

---

## 3. מבנה הפתרון

```
.
├── RequestManager.slnx
├── src/
│   ├── Domain/RequestManager.Domain.csproj
│   │   ├── Entities/{ServiceRequest.cs, StatusHistory.cs}
│   │   ├── Enums/{RequestPriority.cs, RequestStatus.cs}
│   │   └── Rules/RequestStatusTransitions.cs
│   ├── Application/RequestManager.Application.csproj
│   │   ├── Requests/     # DTOs, query models, service/cache interfaces
│   │   └── Class1.cs
│   ├── Infrastructure/RequestManager.Infrastructure.csproj
│   │   ├── Persistence/{AppDbContext.cs, Migrations/}
│   │   ├── Seeding/DataSeeder.cs
│   │   ├── Services/{RequestService.cs, MemoryStatsCache.cs}
│   │   └── DependencyInjection.cs
│   └── Api/RequestManager.Api.csproj
│       ├── Controllers/{RequestsController.cs, WeatherForecastController.cs}
│       ├── Middleware/ApiExceptionHandler.cs
│       ├── Program.cs, appsettings.json, Properties/launchSettings.json
│       └── WeatherForecast.cs
├── tests/
│   ├── UnitTests/{UnitTests.csproj, RequestStatusTransitionsTests.cs}
│   └── IntegrationTests/{IntegrationTests.csproj, ApiExceptionHandlerTests.cs, SqlServerIntegrationTests.cs}
├── client/
│   ├── package.json
│   └── src/app/{core/{constants, interceptors, models, services}, features/requests/{components, requests-page.component.ts}}
└── scripts/smoke-test.ps1
```

עקרונות עיצוב:

- **הפרדת שכבות** עם כיוון תלויות אחד (Domain אינו תלוי בדבר).
- **DTOs בלבד** מוחזרים מה-API, ו-Entities אינם נחשפים.
- **פשטות:** ללא MediatR, CQRS או Generic Repository, כי הם אינם נדרשים להיקף הזה (ראו סעיף 12).
- **טיפול בשגיאות מרוכז** ב-`IExceptionHandler` שמחזיר `ProblemDetails` ללא Stack Trace או פרטי SQL בתשובת הלקוח.
- **Logging מובנה:** קוד היישום אינו רושם כותרות פניות או שמות ארגונים; חריגות לא מטופלות נרשמות יחד עם פרטי החריגה.
- **UTC:** כל התאריכים נשמרים ומוחזרים ב-UTC.
- **Enums כמחרוזות** ב-JSON, וערכים מספריים נדחים.
- **DI:** `DbContext` ושירותים הצורכים אותו ב-Scoped. ה-Cache ב-Singleton.

---

## 4. חוזה ה-API

כל הנתיבים תחת `/api/requests`. שגיאות מוחזרות כ-`ProblemDetails`.

| Method | נתיב | תיאור | קודי תשובה |
|---|---|---|---|
| GET | `/api/requests` | רשימה עם סינון, חיפוש, מיון ודפדוף | 200, 400 |
| GET | `/api/requests/{id}` | פנייה בודדת | 200, 404 |
| PATCH | `/api/requests/{id}/status` | עדכון סטטוס | 200, 400, 404, 409, 422 |
| GET | `/api/requests/{id}/history` | היסטוריית שינויי סטטוס (החדש ראשון) | 200, 404 |
| POST | `/api/requests/bulk-status` | עדכון סטטוס לעד 100 פניות | 200, 400 |
| GET | `/api/requests/stats` | נתונים מסכמים | 200 |

### פרמטרים ב-`GET /api/requests`

| פרמטר | תיאור |
|---|---|
| `status` | `New`, `InProgress`, `Waiting`, `Completed` |
| `priority` | `Low`, `Medium`, `High` |
| `organizationName` | התחלת שם הארגון (starts with) |
| `assignedTo` | התאמה מדויקת לשם המטפל |
| `createdFrom`, `createdTo` | טווח תאריכי יצירה. `createdTo` כולל את היום כולו |
| `search` | חיפוש טקסטואלי לפי **תחילת הטקסט** (Prefix, `text%`) ב-`Title` וב-`OrganizationName` (מינימום 2 תווים) |
| `sortBy` | `createdAt` (ברירת מחדל), `updatedAt`, `priority` |
| `sortDir` | `asc` / `desc` (ברירת מחדל `desc`) |
| `page` | מספר עמוד, מ-1 ומעלה |
| `pageSize` | 1 עד 100 (ברירת מחדל 20) |

תשובה: `{ items, page, pageSize, totalCount }`. ל-`Id` יש תפקיד של Tie-breaker במיון, כדי לשמור על סדר יציב בין עמודים.

דוגמה מתשובת API בפועל (עמוד בגודל 1):

```json
{
  "items": [
    {
      "id": 37155,
      "title": "Restore access for the reporting workspace",
      "organizationName": "Organization 039",
      "status": "New",
      "priority": "Low",
      "assignedTo": null,
      "createdAt": "2026-12-08T23:15:19.9423249Z",
      "updatedAt": "2026-12-08T23:24:50.3523938Z",
      "rowVersion": "AAAAAAAJ2P4="
    }
  ],
  "page": 1,
  "pageSize": 1,
  "totalCount": 49980
}
```

### עדכון סטטוס

```http
PATCH /api/requests/{id}/status
X-User-Name: Dana          (אופציונלי, ברירת מחדל "anonymous")

{ "newStatus": "InProgress", "rowVersion": "<ערך Base64 שהתקבל ב-GET>" }
```

| קוד | משמעות |
|---|---|
| 200 | עודכן; גוף התשובה ריק. יש לקרוא שוב את הפנייה כדי לקבל `rowVersion` עדכני |
| 400 | קלט לא תקין (סטטוס לא מוכר, `rowVersion` חסר או שגוי) |
| 404 | הפנייה לא קיימת |
| 409 | `rowVersion` לא עדכני (עדכון מתחרה) |
| 422 | מעבר סטטוס אסור |

השרת בודק קודם את תקינות הגוף והכותרת ומחזיר 400 אם אינם תקינים. לאחר מכן השירות בודק לפי הסדר: פנייה קיימת (404), `rowVersion` (409), מעבר מותר (422).

### מעברי סטטוס מותרים

```
New → InProgress
InProgress → Waiting | Completed
Waiting → InProgress
Completed → (סופי)
```

### Aggregations (`GET /api/requests/stats`)

1. מספר פניות לפי **סטטוס**.
2. מספר פניות לפי **עדיפות**.

שניהם מחושבים ב-`GROUP BY` בבסיס הנתונים. התשובה מכילה מערכים `byStatus` ו-`byPriority`, ובכל איבר שדה enum ושדה `count`. בקריאה בפועל התקבלו:

```json
{
  "byStatus": [
    { "status": "New", "count": 49979 },
    { "status": "InProgress", "count": 28135 },
    { "status": "Waiting", "count": 16887 },
    { "status": "Completed", "count": 4999 }
  ],
  "byPriority": [
    { "priority": "Low", "count": 49882 },
    { "priority": "Medium", "count": 35176 },
    { "priority": "High", "count": 14942 }
  ]
}
```

---

## 5. בסיס הנתונים והאינדקסים

### בחירת בסיס הנתונים: SQL Server

- התאמה טבעית ל-.NET ול-EF Core, כולל תמיכה מובנית ב-`rowversion` לצורך Optimistic Concurrency ברמת בסיס הנתונים.
- טרנזקציות ו-Constraints מלאים עבור כתיבת סטטוס והיסטוריה באופן אטומי.
- נתוני הפניות הם יחסיים, עם סכמה קבועה ושאילתות סינון/מיון/קיבוץ שמתאימות היטב ל-SQL.

### מודל

- **ServiceRequest**: `Id`, `Title`, `OrganizationName`, `Status`, `Priority`, `AssignedTo` (nullable), `CreatedAt`, `UpdatedAt`, `RowVersion`.
- **StatusHistory**: `Id`, `RequestId` (FK), `PreviousStatus`, `NewStatus`, `ChangedAt`, `ChangedBy`.

### אינדקסים

שני אינדקסים נוספו במיגרציות `AddRequestTitleIndex` ו-`OptimizeCreatedAtSearchIndex`.

| שם האינדקס | מפתחות (כיוון) | INCLUDE | תרחיש |
|---|---|---|
| `PK_ServiceRequests` | `Id ASC` | — | מפתח ראשי ושליפת פרטי פנייה |
| `IX_ServiceRequests_AssignedTo` | `AssignedTo ASC` | — | סינון לפי מטפל |
| `IX_ServiceRequests_CreatedAt_Id` | `CreatedAt DESC, Id DESC` | `Title, OrganizationName` | מיון ודפדוף ברירת מחדל; העמודות המוכללות מכסות את כותרת הפנייה והארגון |
| `IX_ServiceRequests_OrganizationName` | `OrganizationName ASC` | — | סינון Prefix לפי שם ארגון |
| `IX_ServiceRequests_Priority` | `Priority ASC` | — | סינון ומיון לפי עדיפות |
| `IX_ServiceRequests_Status` | `Status ASC` | — | סינון וקיבוץ לפי סטטוס |
| `IX_ServiceRequests_Title` | `Title ASC` | — | חיפוש Prefix בכותרת |
| `IX_ServiceRequests_UpdatedAt` | `UpdatedAt ASC` | — | סינון ומיון לפי תאריך עדכון |
| `PK_StatusHistories` | `Id ASC` | — | מפתח ראשי להיסטוריה |
| `IX_StatusHistories_RequestId` | `RequestId ASC` | — | שליפת היסטוריה לפי פנייה |

### איך נמנעת טעינת כל הנתונים לזיכרון

- המערכת בונה `IQueryable` ומוסיפה `Where` רק לפילטרים שנשלחו.
- הסינון, המיון (`OrderBy`), הדפדוף (`Skip/Take`) וה-`Count` מתבצעים ב-SQL. הספירה היא שאילתה נפרדת; אין `ToList()` מקדים שמביא את הפניות לזיכרון.
- קריאות משתמשות ב-`AsNoTracking` ובהקרנה (Projection) ישירה ל-DTO, כך שנשלפים רק העמודות והשורות של העמוד הנוכחי.
- בשאילתת הרשימה הדפדוף מתבצע על ה-`Id`-ים בלבד, ורק ה-Id-ים של העמוד הנוכחי משמשים לשליפת שאר השדות באותה הצהרת SQL.
- `pageSize` מוגבל ל-100, כדי לחסום שליפות גדולות.
- ה-Aggregations מחושבים ב-`GROUP BY` בבסיס הנתונים, ומוחזרות רק מספר שורות קטן.

### הערה לגבי חיפוש

החיפוש הוא **Prefix** (`LIKE 'text%'`) על `Title` ועל `OrganizationName`. החיפוש הוא לפי תחילת הכותרת או תחילת שם הארגון, ולא לפי מופע של הטקסט בכל מקום. הסיבה: `LIKE '%text%'` (Contains) אינו יכול להשתמש ב-Index Seek ב-B-tree ודורש סריקה של הטבלה. נימוק מלא וחלופות בסעיף 12.

---

## 6. עדכון סטטוס, Concurrency והיסטוריה

### Optimistic Concurrency

- ל-`ServiceRequest` יש עמודת `RowVersion` המוגדרת ב-EF Core באמצעות `IsRowVersion()` וממופה ל-SQL `rowversion`; SQL Server מעדכן אותה בכל שינוי.
- הלקוח שולח את ה-`rowVersion` שקיבל בקריאה. השרת מציב אותו כ-`OriginalValue` של ה-`RowVersion` לפני `SaveChanges`.
- EF Core מוסיף ל-`UPDATE` תנאי `WHERE Id = @id AND RowVersion = @original`. אם הרשומה השתנתה בינתיים, אף שורה לא תעודכן, והנזרקת `DbUpdateConcurrencyException` מומרת ל-**409 Conflict**.
- כך הבדיקה נאכפת **בבסיס הנתונים עצמו**, ולא רק בקוד או ב-UI, ולכן אין Lost Update. בעדכונים מתחרים בדיוק אחד מצליח.
- ב-Controller בדיקות הגוף והכותרת מחזירות 400 לפני קריאת השירות. לאחר מכן השירות בודק 404, השוואת `rowVersion` שמחזירה 409, ורק אז מעבר אסור שמחזיר 422.

### עקביות

- שינוי הסטטוס, `UpdatedAt` ושורת ה-`StatusHistory` נשמרים ב-`SaveChanges` **אחד**, ולכן באותה טרנזקציה. אין מצב שבו הסטטוס השתנה בלי היסטוריה או להפך.
- `UpdatedAt` מתעדכן בכל עדכון מוצלח, ו-`RowVersion` מתעדכן על ידי בסיס הנתונים.

### היסטוריה (Audit)

לכל שינוי סטטוס נשמרת שורה עם `RequestId`, `PreviousStatus`, `NewStatus`, `ChangedAt` ו-`ChangedBy`. שם המשתמש מגיע מהכותרת `X-User-Name` (ברירת מחדל `anonymous`).

> **הערה:** אין אימות משתמשים במערכת (הוא מחוץ להיקף המבדק), ולכן `ChangedBy` נלקח מכותרת שהלקוח שולח. בסביבת ייצור הוא יילקח מזהות מאומתת.

---

## 7. עדכון מרובה (Bulk)

```http
POST /api/requests/bulk-status

{
  "newStatus": "InProgress",
  "items": [ { "id": 37155, "rowVersion": "AAAAAAAJ2P4=" } ]
}
```

דוגמת התשובה בפועל לאותה בקשה:

```json
{
  "succeeded": 1,
  "failed": 0,
  "outcomes": [
    { "id": 37155, "outcome": "Updated" }
  ]
}
```

### ולידציה

בין 1 ל-100 פריטים, ללא `id` כפולים. אחרת מוחזר 400 לפני כל עבודה.

### התנהגות: Partial Success

כל פריט מטופל ונשמר **בנפרד**, וכשל של פריט אחד אינו מבטל את האחרים. התשובה היא 200 עם סיכום ופירוט לכל פריט:

| Outcome | משמעות |
|---|---|
| `Updated` | עודכן בהצלחה (כולל שורת היסטוריה) |
| `NotFound` | הפנייה לא קיימת |
| `Conflict` | `rowVersion` לא עדכני |
| `InvalidTransition` | מעבר סטטוס אסור |

התשובה כוללת `succeeded`, `failed` ורשימת תוצאות לכל `id`.

### נימוק לבחירה

- **Partial Success** מתאים לפעולה שבה משתמש בוחר עד 100 פניות. כשל בפנייה אחת (שמישהו אחר עדכן בינתיים) לא אמור לבטל 99 עדכונים תקינים.
- במערכת עם עדכונים מקבילים של משתמשים רבים, All-or-Nothing היה נכשל בתדירות גבוהה, ומחייב טרנזקציה ארוכה ונעילות רבות.
- הלקוח מקבל תשובה ברורה, יודע בדיוק מה הצליח ומה נכשל, ויכול לטפל רק בכושלים.
- **החלופה** (All-or-Nothing) מתאימה כשהפריטים תלויים זה בזה. כאן הם בלתי תלויים.

### פרטי מימוש

אחרי כל פריט מתבצע `ChangeTracker.Clear()`, כדי שכשל Concurrency בפריט אחד לא ישאיר מצב מלוכלך שישפיע על הפריטים הבאים.

---

## 8. Cache ו-Invalidation

### מה נשמר ולמה

נתוני ה-`stats` (ספירות לפי סטטוס ועדיפות). נימוק:

- הם מוצגים בכל כניסה לדף ונשלפים בתדירות גבוהה.
- הם מחושבים בקיבוץ על כל הטבלה, ולכן הם יקרים יחסית ביחס לשאר השאילתות.
- הם זהים לכל המשתמשים, ולכן אין בעיה של הרשאות או התאמה אישית.
- הם נוטים לשינויים קטנים יחסית, ולכן אפשר לשמור אותם לזמן קצר.

### מימוש

- `IStatsCache` מעל `IMemoryCache`, מוזרק ב-Singleton.
- **Expiration:** 60 שניות.
- **Invalidation:** המטמון מנוקה אחרי **כל** עדכון סטטוס מוצלח, ואחרי עדכון מרובה (בבלוק `finally`, גם אם חלק מהפריטים נכשלו). ה-Stats אחרי עדכון משקפים מיד את המצב החדש ולא מחכים לפקיעת ה-Expiration.
- הלקוח מרענן את ה-Stats אחרי כל עדכון מוצלח.

### התאמה לסביבה עם מספר מופעי שרת

`IMemoryCache` הוא מקומי לכל מופע. בסביבה עם כמה מופעים, עדכון שהתבצע במופע A לא ינקה את ה-Cache של מופע B, והוא יציג מידע מיושן עד 60 שניות. ההתאמה הנדרשת:

1. **Distributed Cache** משותף (למשל Redis דרך `IDistributedCache`), כך שכל המופעים קוראים וכותבים לאותו Cache והניקוי משפיע על כולם.
2. חלופה פשוטה יותר: לקצר את ה-Expiration ולהשלים עם מידע מעט מיושן, אם העסק מאפשר זאת.
3. חלופה: Pub/Sub (למשל Redis) להפצת אירוע Invalidation לכל המופעים.

הממשק `IStatsCache` מאפשר להחליף את המימוש בלי לשנות את שאר הקוד.

---

## 9. צד לקוח (Angular)

### מבנה

- **`RequestsApiService`**: גישה ל-API בלבד (`HttpClient`), בלי לוגיקת UI.
- **`RequestsPageComponent`**: רכיב חכם (Smart) שמנהל את המצב ואת זרמי ה-RxJS.
- **רכיבי תצוגה** (`RequestFiltersComponent`, `RequestsTableComponent`, `PaginationComponent`, `StatsPanelComponent`, `StatusChangeDialogComponent`, `HistoryPanelComponent`): מקבלים ומחזירים נתונים דרך `@Input/@Output`.
- **Interceptor** שמחלץ הודעות מ-`ProblemDetails`, עוטף אותן ב-`ApiRequestError` ושולח `X-User-Name` מה-`localStorage`.
- הרכיבים משתמשים ב-`ChangeDetectionStrategy.OnPush`. אין `any` בקוד; `strict` ו-`strictTemplates` אינם מופעלים בקובצי TypeScript.

### דרישות המבדק

| דרישה | מימוש |
|---|---|
| חיפוש, סינון, מיון ודפדוף בצד השרת | כל שינוי שולח בקשה חדשה עם הפרמטרים לשרת |
| Debounce לחיפוש | `debounceTime(300)` עם `distinctUntilChanged`. חיפוש קצר מ-2 תווים אינו נשלח |
| ביטול בקשות קודמות | `switchMap` על זרם מצב השאילתה |
| Loading / Empty / Error | כולל כפתור Retry ו-Clear filters |
| עדכון סטטוס | מוצגים רק המעברים המותרים |
| טיפול ב-409 | הודעת Conflict וכפתור Reload לטעינת הגרסה העדכנית |
| Aggregations | פאנל סטטיסטיקה שמתרענן אחרי עדכון יחיד מוצלח או Bulk עם הצלחה |
| היסטוריה | פאנל צד לכל פנייה |
| Bulk | בחירה מרובה, תוצאה לכל פריט |

---

## 10. ביצועים

נמדדו `GET /api/requests` ו-`GET /api/requests/stats` מול 100,000 פניות ב-SQL Server Express מקומי. ה-API חומם באמצעות `/health` וקריאת חימום לכל שאילתת רשימה לפני המדידה.

### שיטת המדידה

- זמני תגובה נמדדו ב-`HttpClient`; לכל פעולה נמדדו 5 קריאות והוצג החציון.
- שאילתות SQL במבנה שהופק על ידי EF Core נבדקו עם:

```sql
SET STATISTICS IO ON;
SET STATISTICS TIME ON;
```

- תוכנית הביצוע בפועל נבדקה עם `SET STATISTICS XML ON`.

### תוצאות (לפני ואחרי האופטימיזציה)

| פעולה | לפני | אחרי |
|---|---|---|
| `GET /api/requests` (ברירת מחדל) | 1,336 ms | 27.3 ms |
| `GET /api/requests?search=abc` | 1,041 ms | 92.4 ms |
| `GET /api/requests?status=New` | 144 ms | 17.6 ms |
| עמוד 4000 (`pageSize=20`) | Timeout (כ-30 שניות) | 53.8 ms |
| `GET /api/requests/stats` (קריאה ראשונה / מהמטמון) | | 60.4 / 1.1 ms |

Logical reads:

- שאילתת הנתונים ללא פילטרים: 2,532 → 64.
- ספירה בחיפוש `abc`: 2,532 → 6.
- שאילתת נתונים בחיפוש `abc`: 2,532 → 6; בחיפוש זה לא נמצאו התאמות בנתוני ה-seed.
- דפדוף עמוק (עמוד 4000): 5,048 → 5,152 reads; זמן SQL נמדד 31 ms.

### מה נמצא ומה תוקן

1. **מיון ודפדוף.** מיון הרשימה כולל Tie-breaker באותו כיוון (`CreatedAt DESC, Id DESC`); מיגרציית `OptimizeCreatedAtSearchIndex` יוצרת אינדקס תואם עם `INCLUDE (Title, OrganizationName)`.
2. **שליפת עמוד.** השאילתה מדפדפת על מזהי העמוד ורק אחר כך שולפת את יתר העמודות עבורם; תוכנית הביצוע שנבדקה כללה סריקה של אינדקס המיון וחיפוש clustered לפי המזהים.
3. **חיפוש Prefix.** בתוכנית הביצוע של ספירת חיפוש `Set%` נצפו `Index Seek` ב-`IX_ServiceRequests_Title` וב-`IX_ServiceRequests_OrganizationName`. בתוכנית של שליפת הרשימה נצפו סריקה של אינדקס המיון וחיפושי מפתח לפי ה-Id.
4. **Timeout.** `ApiExceptionHandler` מחזיר **504** עם `ProblemDetails` לביטול/timeout של מסד הנתונים; בתשובת ה-timeout אין פרטי SQL.

### Bottleneck שנשאר

דפדוף עמוק בשיטת `OFFSET` עדיין סורק את האינדקס המסודר כדי לדלג על שורות. בעמוד 4000 נמדדו 5,152 logical reads ו-31 ms בהרצת SQL ישירה; תוכנית הביצוע הציגה `Index Scan` ב-`IX_ServiceRequests_CreatedAt_Id`. שיפור אפשרי הוא Keyset Pagination (ראו סעיף 13).

### הערה על תקרית ה-Timeout המקורית

טיוטת התיעוד תיארה אירוע Timeout היסטורי של כ-30 שניות. בבדיקה הנוכחית לא בוצעה בדיקת עומס מקביל ולא ניתן לאמת את סיבת האירוע או אם היה Blocking. בהרצה הנוכחית עמוד 4000 החזיר תוצאה בתוך חציון של 53.8 ms; אין בכך אימות של תנאי האירוע ההיסטורי.

---

## 11. בדיקות אוטומטיות

ההרצות שבוצעו:

```powershell
dotnet test
```

```powershell
Set-Location client
npm exec -- ng test --watch=false
```

### Backend — 25 מקרי בדיקה

| שם בדיקה | סוג | מה היא מכסה |
|---|---|---|
| `IsAllowed_ReturnsTrueForAllowedTransitions` | Unit (4) | מעברים מותרים |
| `IsAllowed_ReturnsFalseForForbiddenTransitions` | Unit (12) | מעברים אסורים |
| `ApiExceptionHandlerTests.TimeoutReturnsFriendlyProblemDetailsWithoutExceptionDetails` | Integration | 504 ו-ProblemDetails ללא פרטי החריגה בתשובה |
| `GetRequests_AppliesCombinedFiltersSortAndPaging` | Integration | סינון, מיון ודפדוף מול API ומסד נתונים |
| `GetRequests_RemainsResponsiveAndHandlesSearchSortAndDeepPagingAtScale` | Integration | seed של 100,000 פניות, חיפוש, מיון, דפדוף עמוק ו-Stats |
| `GetRequests_ReturnsBadRequestForInvalidParameters` (3 נתונים) | Integration (3) | 400 עבור `page=0`, `pageSize=101`, `sortBy=invalid` |
| `UpdateStatus_ConcurrentRequestsWithSameRowVersionHaveOneSuccess` | Integration | תשובת 200 אחת, 409 אחת ורשומת היסטוריה אחת |
| `BulkStatusUpdate_ReturnsPerRequestMixedResults` | Integration | תוצאות Updated, InvalidTransition ו-NotFound |
| `UpdateStatus_InvalidatesStatsCacheImmediately` | Integration | רענון Stats לאחר עדכון |

התוצאה בפועל: 16 בדיקות Unit ו-9 בדיקות Integration עברו. בדיקות האינטגרציה יוצרות מסד SQL Server Express זמני ומוחקות אותו בסיום; הן אינן משתמשות ב-InMemory.

### Frontend — 4 מקרי בדיקה

| שם בדיקה | מה היא מכסה |
|---|---|
| `builds list query parameters from server-side filters and paging` | בניית פרמטרי סינון ודפדוף |
| `omits empty filters and search shorter than two characters` | השמטת פילטרים ריקים וחיפוש קצר |
| `debounces search and cancels the previous list request` | Debounce וביטול בקשה קודמת |
| `shows a clear conflict message when a status update returns 409` | הודעת Conflict ופעולת Reload |

התוצאה בפועל: 4 בדיקות Frontend עברו.

---

## 12. החלטות טכנולוגיות משמעותיות

### החלטה 1: Optimistic Concurrency עם `rowversion` במקום נעילה (Pessimistic)

- **בחרנו:** עמודת `rowversion` ובדיקה בתנאי ה-`UPDATE`.
- **חלופה שנשקלה:** נעילת שורות (`UPDLOCK`) או טרנזקציות ארוכות.
- **נימוק:** רוב העדכונים אינם מתנגשים, ו-Optimistic לא מחזיק נעילות ואינו חוסם משתמשים אחרים. הוא מתאים למערכת מרובת משתמשים, וה-409 נותן ללקוח הזדמנות לטעון מחדש. החסרון הוא שבהתנגשות המשתמש צריך לנסות שוב.

### החלטה 2: ארכיטקטורה פשוטה (שכבות רגילות) במקום CQRS / MediatR / Repository

- **בחרנו:** Controllers, שירותים ו-`DbContext` ישירות.
- **חלופה שנשקלה:** CQRS עם MediatR ו-Generic Repository.
- **נימוק:** המבדק מדגיש שאין יתרון ב-Over Engineering. ל-EF Core כבר יש דפוסי Unit of Work ו-Repository, ולהיקף הזה שכבות נוספות היו מוסיפות קוד בלי ערך.

### החלטה 3: חיפוש Prefix במקום Contains

- **בחרנו:** `LIKE 'text%'` על `Title` ועל `OrganizationName`, עם אינדקסים.
- **חלופות שנשקלו:** (א) `LIKE '%text%'` שמחזיר תוצאות לפי מופע בכל מקום אך דורש סריקת טבלה, (ב) Full-Text Search של SQL Server.
- **נימוק:** על 100,000 רשומות ה-Contains היה איטי יחסית והתקשה לעמוד בעומס מקביל. Prefix נותן Index Seek ויעיל בסדר גודל. Full-Text היה פותר גם את בעיית ה-Contains, אך מוסיף רכיב התקנה והגדרה (Full-Text Catalog) ומורכבות שאינה נדרשת בהיקף הזה.
- **המחיר:** חיפוש `abc` מוצא כותרות או ארגונים שמתחילים ב-`abc` ולא כאלה שמכילים אותו באמצע.

### החלטה 4 (נוספת): Partial Success בעדכון מרובה

ראו נימוק בסעיף 7.

---

## 13. מגבלה ידועה ושיפור עתידי

### מגבלה ידועה

חיפוש הטקסט הוא לפי תחילת הכותרת או שם הארגון (Prefix) ולא לפי מופע בכל מקום (ראו סעיף 12). בנוסף, ה-Cache מקומי לכל מופע שרת (`IMemoryCache`), ובסביבה עם כמה מופעים עלול להיות מידע מיושן עד 60 שניות (ראו סעיף 8). אין אימות משתמשים, ו-`ChangedBy` נלקח מכותרת.

### מה אפשר לשפר

- Full-Text Search לחיפוש חופשי (Contains) מבלי לוותר על הביצועים.
- אימות והרשאות, והעברת `ChangedBy` מזהות מאומתת.
- Distributed Cache (Redis).
- Keyset Pagination לדפים עמוקים.
- Health Checks ו-Observability (Metrics ו-Tracing).

---

## 14. שימוש בכלי AI

השימוש בכלי AI מותר במבדק. אני אחראית לכל הקוד המוגש.

| כלי | באילו חלקים 
|---|---|---|
| Claude | פירוק האפיון לשלבים, כתיבת קובץ הנחיות ופרומפטים ל-Copilot, תכנון עבודה, טיוטת README 
| GitHub Copilot (Agent) | כתיבת קוד Backend, Frontend ובדיקות לפי הפרומפטים 

מה בדקתי ושיניתי ידנית:

- לדוגמה — הרצת כל הבדיקות הידניות על ה-API (404, 409, 422 ועוד)
-  אבחון בעיית ה-Timeout בשאילתת הרשימה ותיקונה
- בדיקת Concurrency עם בקשות מקבילות והשוואה למצב ב-DB

---

## 15. תכנון עבודה וחלוקה למשימות


### Epic A: תשתית ונתונים

| # | משימה | מה נדרש | תוצר | תלות | הערכה | דרישה |
|---|---|---|---|---|---|---|
| A1 | הקמת פתרון ושכבות | מבנה Solution, הפניות בין פרויקטים, קובץ הנחיות | פרויקטים שעוברים Build | - | 1.5 | 10 |
| A2 | תכנון מודל נתונים ואינדקסים | Entities, Enums, כללי מעבר, DbContext, Migration | Migration ראשוני | A1 | 3 | 1, 6 |
| A3 | נתוני בדיקה | Seeder עם SqlBulkCopy, `--reset`, Seed קבוע | 100,000 רשומות בהרצה חוזרת | A2 | 2 | מבנה פנייה |

### Epic B: API

| # | משימה | מה נדרש | תוצר | תלות | הערכה | דרישה |
|---|---|---|---|---|---|---|
| B1 | שליפת רשימה | סינון, חיפוש, מיון, דפדוף, Validation, DTOs | `GET /api/requests` | A2 | 4 | 1 |
| B2 | טיפול בשגיאות גלובלי | `IExceptionHandler`, ProblemDetails, Logging | תשובות שגיאה אחידות | A1 | 2 | 10 |
| B3 | עדכון סטטוס ו-Concurrency | PATCH, rowversion, 404/409/422 | `PATCH .../status` | B1, B2 | 4 | 2 |
| B4 | היסטוריה (Audit) | כתיבה באותה טרנזקציה ו-Endpoint קריאה | `GET .../history` | B3 | 2 | 3 |
| B5 | עדכון מרובה | עד 100, Partial Success, דוח לכל פריט | `POST .../bulk-status` | B3, B4 | 3 | 4 |
| B6 | Aggregations ו-Cache | `GROUP BY`, `IStatsCache`, Expiration ו-Invalidation | `GET .../stats` | B3, B5 | 3 | 1, 7 |

### Epic C: Frontend

| # | משימה | מה נדרש | תוצר | תלות | הערכה | דרישה |
|---|---|---|---|---|---|---|
| C1 | שלד Angular ו-Services | פרויקט, Models, `RequestsApiService`, Interceptor | חיבור ל-API | B1 | 2 | 5 |
| C2 | רשימה, סינון, מיון ודפדוף | Debounce, `switchMap`, מצבי UI | דף רשימה עובד | C1 | 5 | 5 |
| C3 | עדכון סטטוס ו-409 | דיאלוג, מעברים מותרים, טיפול ב-Conflict | עדכון מהממשק | C2, B3 | 3 | 5 |
| C4 | היסטוריה, Stats ו-Bulk | פאנל היסטוריה, פאנל סטטיסטיקה, בחירה מרובה | פיצ'רים מלאים | C3, B4, B5, B6 | 4 | 5 |

### Epic D: איכות, ביצועים ותיעוד

| # | משימה | מה נדרש | תוצר | תלות | הערכה | דרישה |
|---|---|---|---|---|---|---|
| D1 | בדיקות Backend | Unit ו-Integration (סינון, ולידציה, Conflict, Bulk, Stats) | `dotnet test` ירוק | B1 עד B6 | 4 | 8 |
| D2 | בדיקות Frontend | Service, Debounce, 409 | `ng test` ירוק | C2, C3 | 2 | 8 |
| D3 | מדידות ביצועים | Execution Plan, אינדקסים, Bottleneck, תיקונים | סעיף 10 מלא | B1, B6 | 3 | 6 |
| D4 | בדיקות קצה מקצה לקצה | סקריפט Smoke, בדיקות מקרי קצה | דוח אימות | הכל | 3 | 8 |
| D5 | תיעוד והגשה | README, תכנון עבודה, העלאה ל-Git (בלי ZIP) | Repository מוכן להגשה | הכל | 3 | 11 |

### סדר ביצוע

```
A1 → A2 → A3
        ↘
         B2, B1 → B3 → B4 → B5 → B6
                    ↘         ↘
                     C1 → C2 → C3 → C4
B1..B6 → D1      C2,C3 → D2      B1,B6 → D3      הכל → D4 → D5
```

**סה"כ הערכה:** כ-45.5 שעות.

---

## 16. מיפוי דרישות המבדק למימוש

| # | דרישה | מימוש | איפה בתיעוד |
|---|---|---|---|
| 1 | שליפת נתונים (Pagination, סינון, חיפוש, מיון, Aggregations, CancellationToken, DTOs) | `GET /api/requests`, `GET /api/requests/stats` | 4, 5 |
| 2 | עדכון סטטוס ותחרותיות | `PATCH`, `rowversion`, 404/409/422 | 6 |
| 3 | היסטוריית שינויים | `StatusHistory` ו-`GET .../history` | 6 |
| 4 | Bulk עד 100 | `POST .../bulk-status`, Partial Success | 7 |
| 5 | Angular | `client/` | 9 |
| 6 | ביצועים | Plan, אינדקסים, Bottleneck | 10 |
| 7 | Cache | `IStatsCache`, Expiration, Invalidation, Scale-out | 8 |
| 8 | בדיקות אוטומטיות | Unit ו-Integration | 11 |
| 9 | תכנון עבודה | משימות, תלויות והערכות | 15 |
| 10 | איכות קוד | שכבות, DI, Async, ProblemDetails, Logging | 3 |
| 11 | תיעוד | מסמך זה | כולו |

</div>