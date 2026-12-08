param(
    [string]$BaseUrl = "http://localhost:5264"
)

$ErrorActionPreference = "Stop"
$BaseUrl = $BaseUrl.TrimEnd("/")
Add-Type -AssemblyName System.Net.Http
$script:Results = New-Object System.Collections.Generic.List[object]
$script:ActualStatus = "Not run"

function Invoke-Api {
    param(
        [Parameter(Mandatory = $true)][string]$Method,
        [Parameter(Mandatory = $true)][string]$Path,
        [object]$Body,
        [hashtable]$Headers
    )

    $invokeParameters = @{
        Uri             = "$BaseUrl$Path"
        Method          = $Method
        UseBasicParsing = $true
        ErrorAction     = "Stop"
    }

    if ($PSBoundParameters.ContainsKey("Body")) {
        $invokeParameters.Body = ConvertTo-Json -InputObject $Body -Depth 20 -Compress
        $invokeParameters.ContentType = "application/json"
    }

    if ($Headers) {
        $invokeParameters.Headers = $Headers
    }

    $content = ""
    try {
        $response = Invoke-WebRequest @invokeParameters
        $status = [int]$response.StatusCode
        $content = [string]$response.Content
    }
    catch {
        $response = $_.Exception.Response
        if ($null -eq $response) {
            throw
        }

        if ($response.GetType().FullName -eq "System.Net.Http.HttpResponseMessage") {
            $status = [int]$response.StatusCode
            $content = $response.Content.ReadAsStringAsync().GetAwaiter().GetResult()
        }
        else {
            $status = [int]$response.StatusCode
            $stream = $response.GetResponseStream()
            if ($null -ne $stream) {
                $reader = New-Object System.IO.StreamReader($stream)
                try {
                    $content = $reader.ReadToEnd()
                }
                finally {
                    $reader.Dispose()
                }
            }
        }
    }

    $script:ActualStatus = $status
    $json = $null
    if (-not [string]::IsNullOrWhiteSpace($content)) {
        try {
            $json = ConvertFrom-Json -InputObject $content
        }
        catch {
            $json = $null
        }
    }

    return [PSCustomObject]@{
        Status  = $status
        Content = $content
        Json    = $json
        Headers = $response.Headers
    }
}

function Add-Check {
    param(
        [Parameter(Mandatory = $true)][string]$Name,
        [Parameter(Mandatory = $true)][string]$Expected,
        [Parameter(Mandatory = $true)][scriptblock]$Action
    )

    $script:ActualStatus = "No response"
    $passed = $false
    $detail = ""
    try {
        & $Action
        $passed = $true
    }
    catch {
        $detail = $_.Exception.Message
    }

    $script:Results.Add([PSCustomObject]@{
        TestName      = $Name
        ExpectedStatus = $Expected
        ActualStatus   = $script:ActualStatus
        Result         = if ($passed) { "PASS" } else { "FAIL" }
        Details        = $detail
    }) | Out-Null
}

function Assert-Status {
    param($Response, [int]$ExpectedStatus)
    if ($Response.Status -ne $ExpectedStatus) {
        throw "Expected HTTP $ExpectedStatus, got $($Response.Status)."
    }
}

function Get-StatusCount {
    param($Stats, [string]$StatusName)
    $entry = @($Stats.byStatus | Where-Object { $_.status -eq $StatusName } | Select-Object -First 1)
    if ($entry.Count -eq 0) { return [long]0 }
    return [long]$entry[0].count
}

function Get-PriorityCount {
    param($Stats, [string]$PriorityName)
    $entry = @($Stats.byPriority | Where-Object { $_.priority -eq $PriorityName } | Select-Object -First 1)
    if ($entry.Count -eq 0) { return [long]0 }
    return [long]$entry[0].count
}

function Assert-InvalidQuery {
    $response = Invoke-Api -Method GET -Path $script:CurrentInvalidPath
    Assert-Status $response 400
}

function Get-Item {
    param([int]$Id)
    $response = Invoke-Api -Method GET -Path "/api/requests/$Id"
    Assert-Status $response 200
    return $response.Json
}

function Send-ParallelPatches {
    param([int]$Id, [string]$RowVersion)

    $client = New-Object System.Net.Http.HttpClient
    $requests = @()
    try {
        for ($index = 0; $index -lt 2; $index++) {
            $message = New-Object System.Net.Http.HttpRequestMessage(
                [System.Net.Http.HttpMethod]::new("PATCH"),
                "$BaseUrl/api/requests/$Id/status"
            )
            $payload = ConvertTo-Json -InputObject @{
                newStatus = "InProgress"
                rowVersion = $RowVersion
            } -Compress
            $message.Content = New-Object System.Net.Http.StringContent(
                $payload,
                [System.Text.Encoding]::UTF8,
                "application/json"
            )
            $requests += $message
        }

        $firstTask = $client.SendAsync($requests[0])
        $secondTask = $client.SendAsync($requests[1])
        $first = $firstTask.GetAwaiter().GetResult()
        $second = $secondTask.GetAwaiter().GetResult()
        return @([int]$first.StatusCode, [int]$second.StatusCode)
    }
    finally {
        foreach ($request in $requests) { $request.Dispose() }
        $client.Dispose()
    }
}

function Test-SortOrder {
    param([object[]]$Items, [string]$SortBy, [string]$Direction)

    $priorityRank = @{ Low = 1; Medium = 2; High = 3 }
    for ($index = 1; $index -lt $Items.Count; $index++) {
        $previous = $Items[$index - 1]
        $current = $Items[$index]
        if ($SortBy -eq "priority") {
            $previousValue = $priorityRank[[string]$previous.priority]
            $currentValue = $priorityRank[[string]$current.priority]
        }
        else {
            $previousValue = [DateTimeOffset]::Parse([string]$previous.$SortBy)
            $currentValue = [DateTimeOffset]::Parse([string]$current.$SortBy)
        }

        if ($previousValue -eq $currentValue) {
            if ([int]$previous.id -gt [int]$current.id) {
                throw "ID tie-breaker is not ascending for $SortBy."
            }
        }
        elseif ($Direction -eq "asc" -and $previousValue -gt $currentValue) {
            throw "$SortBy is not ascending."
        }
        elseif ($Direction -eq "desc" -and $previousValue -lt $currentValue) {
            throw "$SortBy is not descending."
        }
    }
}

$initial = Invoke-Api -Method GET -Path "/api/requests?page=1&pageSize=100"
Assert-Status $initial 200
if ($initial.Json.totalCount -lt 100000) {
    throw "Seed requirement failed: totalCount is $($initial.Json.totalCount), expected at least 100000."
}
if ($initial.Json.items.Count -lt 20) {
    throw "Seeded database did not return the default page."
}
$script:SampleItems = @($initial.Json.items)
$script:FilterCandidate = $script:SampleItems[0]
$script:AssignedCandidate = @($script:SampleItems | Where-Object { -not [string]::IsNullOrWhiteSpace($_.assignedTo) } | Select-Object -First 1)[0]
$script:NewCandidatesResponse = Invoke-Api -Method GET -Path "/api/requests?status=New&pageSize=100"
Assert-Status $script:NewCandidatesResponse 200
$script:NewCandidates = @($script:NewCandidatesResponse.Json.items)
$script:CompletedResponse = Invoke-Api -Method GET -Path "/api/requests?status=Completed&pageSize=100"
Assert-Status $script:CompletedResponse 200
$script:CompletedCandidate = @($script:CompletedResponse.Json.items)[0]
if ($script:NewCandidates.Count -lt 10 -or $null -eq $script:AssignedCandidate -or $null -eq $script:CompletedCandidate) {
    throw "Seed data lacks the statuses/assignees needed to run the smoke cases."
}

Add-Check "GET requests default page and rowVersion" "200; pageSize=20; totalCount>=100000; every id/rowVersion present" {
    $response = Invoke-Api -Method GET -Path "/api/requests"
    Assert-Status $response 200
    if ($response.Json.pageSize -ne 20 -or $response.Json.totalCount -lt 100000 -or $response.Json.items.Count -ne 20) {
        throw "Default page metadata or item count was incorrect."
    }
    foreach ($item in $response.Json.items) {
        if ($null -eq $item.id -or [string]::IsNullOrWhiteSpace([string]$item.rowVersion)) {
            throw "A listed request is missing id or rowVersion."
        }
        if (-not ([string]$item.createdAt).EndsWith("Z") -or -not ([string]$item.updatedAt).EndsWith("Z")) {
            throw "A request date was not serialized as UTC."
        }
    }
}

Add-Check "GET filter status" "200; includes matching status" {
    $response = Invoke-Api -Method GET -Path "/api/requests?status=$($script:FilterCandidate.status)&pageSize=100"
    Assert-Status $response 200
    if ($response.Json.totalCount -lt 1 -or @($response.Json.items | Where-Object { $_.id -eq $script:FilterCandidate.id }).Count -eq 0) {
        throw "Status filter did not include its source request."
    }
}
Add-Check "GET filter priority" "200; includes matching priority" {
    $response = Invoke-Api -Method GET -Path "/api/requests?priority=$($script:FilterCandidate.priority)&pageSize=100"
    Assert-Status $response 200
    if ($response.Json.totalCount -lt 1 -or @($response.Json.items | Where-Object { $_.id -eq $script:FilterCandidate.id }).Count -eq 0) {
        throw "Priority filter did not include its source request."
    }
}
Add-Check "GET filter organizationName" "200; prefix filter includes source" {
    $prefix = [Uri]::EscapeDataString([string]$script:FilterCandidate.organizationName)
    $response = Invoke-Api -Method GET -Path "/api/requests?organizationName=$prefix&pageSize=100"
    Assert-Status $response 200
    if ($response.Json.totalCount -lt 1 -or @($response.Json.items | Where-Object { $_.id -eq $script:FilterCandidate.id }).Count -eq 0) {
        throw "Organization filter did not include its source request."
    }
}
Add-Check "GET filter assignedTo" "200; includes matching assignee" {
    $assigned = [Uri]::EscapeDataString([string]$script:AssignedCandidate.assignedTo)
    $response = Invoke-Api -Method GET -Path "/api/requests?assignedTo=$assigned&pageSize=100"
    Assert-Status $response 200
    if ($response.Json.totalCount -lt 1 -or @($response.Json.items | Where-Object { $_.id -eq $script:AssignedCandidate.id }).Count -eq 0) {
        throw "Assignee filter did not include its source request."
    }
}
Add-Check "GET filter createdFrom and createdTo" "200; includes date-boundary source" {
    $day = ([DateTimeOffset]::Parse([string]$script:FilterCandidate.createdAt)).ToUniversalTime().ToString("yyyy-MM-dd")
    $response = Invoke-Api -Method GET -Path "/api/requests?createdFrom=$day&createdTo=$day&pageSize=100"
    Assert-Status $response 200
    if ($response.Json.totalCount -lt 1 -or @($response.Json.items | Where-Object { $_.id -eq $script:FilterCandidate.id }).Count -eq 0) {
        throw "Date filter did not include its source request."
    }
}

foreach ($sort in @("createdAt", "updatedAt", "priority")) {
    foreach ($direction in @("asc", "desc")) {
        Add-Check "Combined filter search sort $sort $direction, page 2" "200; order valid; no page overlap" {
            $query = "status=New&priority=Low&organizationName=Organization&search=Organization"
            $firstPage = Invoke-Api -Method GET -Path "/api/requests?$query&sortBy=$sort&sortDir=$direction&page=1&pageSize=5"
            Assert-Status $firstPage 200
            $secondPage = Invoke-Api -Method GET -Path "/api/requests?$query&sortBy=$sort&sortDir=$direction&page=2&pageSize=5"
            Assert-Status $secondPage 200
            if ($firstPage.Json.totalCount -lt 10 -or $firstPage.Json.items.Count -ne 5 -or $secondPage.Json.items.Count -ne 5) {
                throw "Combined search did not return two full pages."
            }
            $allItems = @($firstPage.Json.items) + @($secondPage.Json.items)
            $ids = @($allItems | ForEach-Object { [int]$_.id })
            if (($ids | Select-Object -Unique).Count -ne $ids.Count) {
                throw "Duplicate request IDs appeared between pages."
            }
            Test-SortOrder -Items $allItems -SortBy $sort -Direction $direction
        }
    }
}

$invalidQueries = @(
    @{ Name = "page=0"; Query = "page=0" },
    @{ Name = "pageSize=0"; Query = "pageSize=0" },
    @{ Name = "pageSize=101"; Query = "pageSize=101" },
    @{ Name = "sortBy=foo"; Query = "sortBy=foo" },
    @{ Name = "sortDir=foo"; Query = "sortDir=foo" },
    @{ Name = "one-character search"; Query = "search=a" },
    @{ Name = "status=Banana"; Query = "status=Banana" },
    @{ Name = "numeric status"; Query = "status=1" },
    @{ Name = "createdFrom after createdTo"; Query = "createdFrom=2026-12-08&createdTo=2026-12-07" }
)
foreach ($invalid in $invalidQueries) {
    $testName = "GET invalid input: $($invalid.Name)"
    $script:CurrentInvalidPath = "/api/requests?$($invalid.Query)"
    Add-Check $testName "400" {
        Assert-InvalidQuery
    }
}

Add-Check "GET request existing id" "200" {
    $response = Invoke-Api -Method GET -Path "/api/requests/$($script:FilterCandidate.id)"
    Assert-Status $response 200
    if ($response.Json.id -ne $script:FilterCandidate.id) { throw "Returned an unexpected request ID." }
}
Add-Check "GET request missing id" "404" {
    $response = Invoke-Api -Method GET -Path "/api/requests/2147483647"
    Assert-Status $response 404
}

$script:PatchCandidate = $script:NewCandidates[0]
Add-Check "PATCH status success with user header" "200; rowVersion changes; UpdatedAt advances; ChangedBy saved" {
    $oldRowVersion = [string]$script:PatchCandidate.rowVersion
    $oldUpdatedAt = [DateTimeOffset]::Parse([string]$script:PatchCandidate.updatedAt)
    $response = Invoke-Api -Method PATCH -Path "/api/requests/$($script:PatchCandidate.id)/status" -Body @{
        newStatus = "InProgress"
        rowVersion = $oldRowVersion
    } -Headers @{ "X-User-Name" = "smoke-test-user" }
    Assert-Status $response 200

    $current = Get-Item -Id ([int]$script:PatchCandidate.id)
    if ($current.rowVersion -eq $oldRowVersion) { throw "rowVersion did not change." }
    if ([DateTimeOffset]::Parse([string]$current.updatedAt) -le $oldUpdatedAt) { throw "UpdatedAt did not advance." }
    $script:PatchHistoryBeforeStale = Invoke-Api -Method GET -Path "/api/requests/$($script:PatchCandidate.id)/history"
    Assert-Status $script:PatchHistoryBeforeStale 200
    if (-not @($script:PatchHistoryBeforeStale.Json | Where-Object { $_.changedBy -eq "smoke-test-user" }).Count) {
        throw "The X-User-Name value was not recorded in status history."
    }
    $script:PatchOldRowVersion = $oldRowVersion
}

Add-Check "PATCH stale rowVersion" "409; no history row added" {
    $response = Invoke-Api -Method PATCH -Path "/api/requests/$($script:PatchCandidate.id)/status" -Body @{
        newStatus = "Waiting"
        rowVersion = $script:PatchOldRowVersion
    }
    Assert-Status $response 409
    $history = Invoke-Api -Method GET -Path "/api/requests/$($script:PatchCandidate.id)/history"
    Assert-Status $history 200
    if ($history.Json.Count -ne $script:PatchHistoryBeforeStale.Json.Count) {
        throw "A failed stale update added a history row."
    }
    $script:ActualStatus = $response.Status
}

Add-Check "PATCH forbidden transition" "422; no history row added" {
    $before = Invoke-Api -Method GET -Path "/api/requests/$($script:CompletedCandidate.id)/history"
    Assert-Status $before 200
    $response = Invoke-Api -Method PATCH -Path "/api/requests/$($script:CompletedCandidate.id)/status" -Body @{
        newStatus = "InProgress"
        rowVersion = [string]$script:CompletedCandidate.rowVersion
    }
    Assert-Status $response 422
    $after = Invoke-Api -Method GET -Path "/api/requests/$($script:CompletedCandidate.id)/history"
    Assert-Status $after 200
    if ($before.Json.Count -ne $after.Json.Count) { throw "A forbidden transition added a history row." }
    $script:ActualStatus = $response.Status
}
Add-Check "PATCH missing request id" "404" {
    $response = Invoke-Api -Method PATCH -Path "/api/requests/2147483647/status" -Body @{
        newStatus = "InProgress"
        rowVersion = "AQIDBAUGBwg="
    }
    Assert-Status $response 404
}
Add-Check "PATCH invalid status" "400" {
    $response = Invoke-Api -Method PATCH -Path "/api/requests/$($script:NewCandidates[2].id)/status" -Body @{
        newStatus = "Banana"
        rowVersion = [string]$script:NewCandidates[2].rowVersion
    }
    Assert-Status $response 400
}
Add-Check "PATCH missing rowVersion" "400" {
    $response = Invoke-Api -Method PATCH -Path "/api/requests/$($script:NewCandidates[3].id)/status" -Body @{
        newStatus = "InProgress"
    }
    Assert-Status $response 400
}
Add-Check "PATCH invalid rowVersion" "400" {
    $response = Invoke-Api -Method PATCH -Path "/api/requests/$($script:NewCandidates[4].id)/status" -Body @{
        newStatus = "InProgress"
        rowVersion = "not-base64!"
    }
    Assert-Status $response 400
}

$script:AnonymousCandidate = $script:NewCandidates[1]
Add-Check "PATCH missing user header defaults to anonymous" "200; ChangedBy=anonymous" {
    $response = Invoke-Api -Method PATCH -Path "/api/requests/$($script:AnonymousCandidate.id)/status" -Body @{
        newStatus = "InProgress"
        rowVersion = [string]$script:AnonymousCandidate.rowVersion
    }
    Assert-Status $response 200
    $history = Invoke-Api -Method GET -Path "/api/requests/$($script:AnonymousCandidate.id)/history"
    Assert-Status $history 200
    if (@($history.Json | Where-Object { $_.changedBy -eq "anonymous" }).Count -ne 1) {
        throw "Missing user header was not recorded as anonymous."
    }
}

$script:ConcurrentCandidate = $script:NewCandidates[5]
Add-Check "PATCH concurrent same rowVersion" "one 200, one 409, one history row" {
    $codes = Send-ParallelPatches -Id ([int]$script:ConcurrentCandidate.id) -RowVersion ([string]$script:ConcurrentCandidate.rowVersion)
    $script:ActualStatus = ($codes -join ", ")
    if (@($codes | Where-Object { $_ -eq 200 }).Count -ne 1 -or @($codes | Where-Object { $_ -eq 409 }).Count -ne 1) {
        throw "Expected one HTTP 200 and one HTTP 409; received $($codes -join ', ')."
    }
    $history = Invoke-Api -Method GET -Path "/api/requests/$($script:ConcurrentCandidate.id)/history"
    Assert-Status $history 200
    if ($history.Json.Count -ne 1) { throw "Expected exactly one status history row." }
    $script:ActualStatus = $codes -join ", "
}

Add-Check "GET history newest first" "200; descending ChangedAt; failed updates add no rows" {
    $history = Invoke-Api -Method GET -Path "/api/requests/$($script:CompletedCandidate.id)/history"
    Assert-Status $history 200
    if ($history.Json.Count -lt 2) { throw "Selected seeded request has insufficient history to check ordering." }
    for ($index = 1; $index -lt $history.Json.Count; $index++) {
        $previous = [DateTimeOffset]::Parse([string]$history.Json[$index - 1].changedAt)
        $current = [DateTimeOffset]::Parse([string]$history.Json[$index].changedAt)
        if ($previous -lt $current) { throw "History is not ordered newest first." }
    }
    if (-not ([string]$history.Json[0].changedAt).EndsWith("Z")) { throw "History timestamp was not serialized as UTC." }
}

$script:BulkCandidates = @($script:NewCandidates[6], $script:NewCandidates[7], $script:NewCandidates[8])
$script:BulkInvalidTransitionCandidate = $script:CompletedResponse.Json.items[1]
Add-Check "POST bulk mixed outcomes and cache invalidation" "200; Updated, Conflict, NotFound, InvalidTransition; stats refreshed" {
    $beforeStatsResponse = Invoke-Api -Method GET -Path "/api/requests/stats"
    Assert-Status $beforeStatsResponse 200
    $beforeStats = $beforeStatsResponse.Json
    $badVersion = [Convert]::ToBase64String([byte[]]@(0, 0, 0, 0, 0, 0, 0, 0))
    if ($badVersion -eq [string]$script:BulkCandidates[1].rowVersion) {
        $badVersion = [Convert]::ToBase64String([byte[]]@(255, 255, 255, 255, 255, 255, 255, 255))
    }
    $batch = @{
        newStatus = "InProgress"
        items = @(
            @{ id = $script:BulkCandidates[0].id; rowVersion = [string]$script:BulkCandidates[0].rowVersion },
            @{ id = $script:BulkCandidates[1].id; rowVersion = $badVersion },
            @{ id = 2147483647; rowVersion = "AQIDBAUGBwg=" },
            @{ id = $script:BulkInvalidTransitionCandidate.id; rowVersion = [string]$script:BulkInvalidTransitionCandidate.rowVersion }
        )
    }
    $response = Invoke-Api -Method POST -Path "/api/requests/bulk-status" -Body $batch
    Assert-Status $response 200
    if ($response.Json.succeeded -ne 1 -or $response.Json.failed -ne 3) { throw "Bulk success/failure counts are incorrect." }
    $outcomes = @($response.Json.outcomes | ForEach-Object { [string]$_.outcome })
    if ($outcomes -notcontains "Updated" -or $outcomes -notcontains "Conflict" -or $outcomes -notcontains "NotFound" -or $outcomes -notcontains "InvalidTransition") {
        throw "Bulk outcomes did not include all four requested result types."
    }
    $afterStatsResponse = Invoke-Api -Method GET -Path "/api/requests/stats"
    Assert-Status $afterStatsResponse 200
    if ((Get-StatusCount $afterStatsResponse.Json "New") -ne ((Get-StatusCount $beforeStats "New") - 1) -or
        (Get-StatusCount $afterStatsResponse.Json "InProgress") -ne ((Get-StatusCount $beforeStats "InProgress") + 1)) {
        throw "Statistics were stale immediately after bulk update."
    }
}

Add-Check "POST bulk rejects 101 items" "400" {
    $items = @()
    for ($index = 1; $index -le 101; $index++) {
        $items += @{ id = $index; rowVersion = "AQIDBAUGBwg=" }
    }
    $response = Invoke-Api -Method POST -Path "/api/requests/bulk-status" -Body @{ newStatus = "InProgress"; items = $items }
    Assert-Status $response 400
}
Add-Check "POST bulk rejects duplicate ids" "400" {
    $request = $script:NewCandidates[9]
    $items = @(
        @{ id = $request.id; rowVersion = [string]$request.rowVersion },
        @{ id = $request.id; rowVersion = [string]$request.rowVersion }
    )
    $response = Invoke-Api -Method POST -Path "/api/requests/bulk-status" -Body @{ newStatus = "InProgress"; items = $items }
    Assert-Status $response 400
}
Add-Check "POST bulk rejects empty list" "400" {
    $response = Invoke-Api -Method POST -Path "/api/requests/bulk-status" -Body @{ newStatus = "InProgress"; items = @() }
    Assert-Status $response 400
}

$script:StatsCandidate = $script:NewCandidates[10]
Add-Check "GET stats totals and immediate single-update refresh" "200; status and priority sums equal total; cache invalidated" {
    $list = Invoke-Api -Method GET -Path "/api/requests?page=1&pageSize=1"
    Assert-Status $list 200
    $beforeResponse = Invoke-Api -Method GET -Path "/api/requests/stats"
    Assert-Status $beforeResponse 200
    $before = $beforeResponse.Json
    $statusTotal = [long](($before.byStatus | Measure-Object -Property count -Sum).Sum)
    $priorityTotal = [long](($before.byPriority | Measure-Object -Property count -Sum).Sum)
    if ($statusTotal -ne $list.Json.totalCount -or $priorityTotal -ne $list.Json.totalCount) {
        throw "Status or priority totals do not match request count."
    }
    $response = Invoke-Api -Method PATCH -Path "/api/requests/$($script:StatsCandidate.id)/status" -Body @{
        newStatus = "InProgress"
        rowVersion = [string]$script:StatsCandidate.rowVersion
    }
    Assert-Status $response 200
    $afterResponse = Invoke-Api -Method GET -Path "/api/requests/stats"
    Assert-Status $afterResponse 200
    if ((Get-StatusCount $afterResponse.Json "New") -ne ((Get-StatusCount $before "New") - 1) -or
        (Get-StatusCount $afterResponse.Json "InProgress") -ne ((Get-StatusCount $before "InProgress") + 1)) {
        throw "Statistics were stale immediately after single update."
    }
    if ((Get-PriorityCount $afterResponse.Json ([string]$script:StatsCandidate.priority)) -ne
        (Get-PriorityCount $before ([string]$script:StatsCandidate.priority))) {
        throw "Priority counts changed after a status-only update."
    }
}

Add-Check "GET /health" "200; Healthy" {
    $response = Invoke-Api -Method GET -Path "/health"
    Assert-Status $response 200
    if ($response.Json.status -ne "Healthy") { throw "Unexpected health response." }
}
Add-Check "GET /WeatherForecast" "200; five forecast DTOs" {
    $response = Invoke-Api -Method GET -Path "/WeatherForecast"
    Assert-Status $response 200
    if ($response.Json.Count -ne 5 -or $null -eq $response.Json[0].date -or $null -eq $response.Json[0].temperatureC) {
        throw "Weather forecast response has an unexpected shape."
    }
}
Add-Check "GET OpenAPI document in Development" "200" {
    $response = Invoke-Api -Method GET -Path "/openapi/v1.json"
    Assert-Status $response 200
    if ($null -eq $response.Json.openapi) { throw "OpenAPI document is missing the openapi version field." }
}
Add-Check "Development CORS preflight" "204; localhost:4200 and requested methods/headers allowed" {
    $response = Invoke-Api -Method OPTIONS -Path "/api/requests" -Headers @{
        Origin = "http://localhost:4200"
        "Access-Control-Request-Method" = "PATCH"
        "Access-Control-Request-Headers" = "content-type,x-user-name"
    }
    Assert-Status $response 204
    if ($response.Headers["Access-Control-Allow-Origin"] -ne "http://localhost:4200") {
        throw "CORS did not allow the Angular development origin."
    }
    $allowedMethods = ([string]$response.Headers["Access-Control-Allow-Methods"]).ToUpperInvariant()
    $allowedHeaders = ([string]$response.Headers["Access-Control-Allow-Headers"]).ToLowerInvariant()
    if (-not $allowedMethods.Contains("GET") -or -not $allowedMethods.Contains("POST") -or
        -not $allowedMethods.Contains("PATCH") -or -not $allowedHeaders.Contains("content-type") -or
        -not $allowedHeaders.Contains("x-user-name")) {
        throw "CORS did not allow the requested method and headers."
    }
}

$script:Results | Format-Table -AutoSize | Out-String -Width 240 | Write-Output
$failed = @($script:Results | Where-Object { $_.Result -eq "FAIL" })
Write-Output ("Total: {0}; Passed: {1}; Failed: {2}" -f $script:Results.Count, ($script:Results.Count - $failed.Count), $failed.Count)
if ($failed.Count -gt 0) {
    exit 1
}
