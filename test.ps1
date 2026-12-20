param([string]$ExecutablePath = (Join-Path $PSScriptRoot 'FloatingClock.exe'))

$ErrorActionPreference = 'Stop'
$assembly = [Reflection.Assembly]::LoadFrom($ExecutablePath)
$windowType = $assembly.GetType('FloatingClockApp.ClockWindow', $true)
$before = [DateTimeOffset]::Now
$window = [Activator]::CreateInstance($windowType)
$after = [DateTimeOffset]::Now
$cells = $window.Content.Child.Children
$chinaOffset = [TimeSpan]::FromHours(8)

if ($cells[0].Text -notin @($before.ToString('HH:mm'), $after.ToString('HH:mm')) -or
    $cells[2].Text -notin @($before.ToOffset($chinaOffset).ToString('HH:mm'), $after.ToOffset($chinaOffset).ToString('HH:mm'))) {
    throw 'The live display does not match the system time and UTC+08:00.'
}
if ($cells[0].Foreground.Color.ToString() -ne '#FF93C5FD' -or
    $cells[2].Foreground.Color.ToString() -ne '#FFFCA5A5') {
    throw 'Expected US time to be light blue (#93C5FD) and China time to be light red (#FCA5A5).'
}

$updateRow = $windowType.GetMethod('UpdateClockRow', [Reflection.BindingFlags]'NonPublic, Static')
$us = [DateTimeOffset]::new(2026, 12, 3, 9, 30, 45, [TimeSpan]::FromHours(-8))
$null = $updateRow.Invoke($null, @($us, $cells[0], $cells[1]))
$null = $updateRow.Invoke($null, @($us.ToOffset($chinaOffset), $cells[2], $cells[3]))

if ($cells[0].Text -ne '09:30' -or $cells[1].Text -ne '12-03 周四' -or
    $cells[2].Text -ne '01:30' -or $cells[3].Text -ne '12-04 周五') {
    throw 'Expected minute precision and each zone''s date and weekday across midnight.'
}

# Verify idle clock hides alarm footer row cleanly
$alarmFooter = $cells[4]
if ($alarmFooter.Visibility -ne [System.Windows.Visibility]::Collapsed) {
    throw 'Expected alarm footer row to stay collapsed when idle.'
}

# Verify ArmAlarm / StopAlarmAndReset UI transitions
$armMethod = $windowType.GetMethod('ArmAlarm', [Reflection.BindingFlags]'NonPublic, Instance')
$stopMethod = $windowType.GetMethod('StopAlarmAndReset', [Reflection.BindingFlags]'NonPublic, Instance')
$null = $armMethod.Invoke($window, @([DateTimeOffset]::UtcNow.AddMinutes(30), $false, ''))
if ($alarmFooter.Visibility -ne [System.Windows.Visibility]::Visible) {
    throw 'Expected alarm footer row to become visible when countdown is armed.'
}
$null = $stopMethod.Invoke($window, @())
if ($alarmFooter.Visibility -ne [System.Windows.Visibility]::Collapsed) {
    throw 'Expected alarm footer row to collapse again after stopping alarm.'
}

# Verify Beijing time (UTC+8) alarm scheduling helper
$helperType = $assembly.GetType('FloatingClockApp.NapAlarmTimeHelper', $true)
$nowUtc = [DateTimeOffset]::new(2026, 12, 6, 5, 30, 0, [TimeSpan]::Zero) # Beijing 13:30
$sameDay = $helperType::CalculateBeijingTargetUtc($nowUtc, 14, 0)
$nextDay = $helperType::CalculateBeijingTargetUtc($nowUtc, 13, 0)
if ($sameDay.ToOffset($chinaOffset).ToString('yyyy-MM-dd HH:mm') -ne '2026-12-06 14:00') {
    throw 'Expected same-day Beijing target scheduling.'
}
if ($nextDay.ToOffset($chinaOffset).ToString('yyyy-MM-dd HH:mm') -ne '2026-12-07 13:00') {
    throw 'Expected past Beijing time to wrap to next day.'
}
if ($helperType::FormatRemainingCompact([TimeSpan]::FromSeconds(1805)) -ne '30:05') {
    throw 'Unexpected compact countdown formatting.'
}

# Verify gentle chime synthesis & anti-speaker-leak offline guard
$engineType = $assembly.GetType('FloatingClockApp.HeadphoneAudioEngine', $true)
$clip = $engineType::GenerateGentleChimeClip(48000)
if ($null -eq $clip -or $clip.FrameCount -ne 240000 -or $clip.Channels -ne 2) {
    throw 'Unexpected gentle chime PCM clip dimensions.'
}

$engine = [Activator]::CreateInstance($engineType)
try {
    $playArgs = [object[]]@('{0.0.0.00000000}.{deadbeef-dead-beef-dead-beefdeadbeef}', $false, '', 0.6, 1.0, $false, $null, $null)
    $started = $engineType.GetMethod('StartPlaybackOnPinnedDevice').Invoke($engine, $playArgs)
    if ($started -ne $false) {
        throw 'Expected playback to refuse offline/nonexistent device instead of falling back to speakers.'
    }
}
finally {
    $engine.Dispose()
}

# Verify deadline timezone conversions (AoE, Beijing, Local PST/PDT DST)
$dlHelper = $assembly.GetType('FloatingClockApp.DeadlineHelper', $true)
$tzKindType = $assembly.GetType('FloatingClockApp.DeadlineTimeZoneKind', $true)
$urgencyType = $assembly.GetType('FloatingClockApp.DeadlineUrgency', $true)
$projType = $assembly.GetType('FloatingClockApp.DeadlineProject', $true)
$msType = $assembly.GetType('FloatingClockApp.DeadlineMilestone', $true)
$storeType = $assembly.GetType('FloatingClockApp.DeadlineStore', $true)

$tzAoE = [Enum]::Parse($tzKindType, 'AoE')
$tzBeijing = [Enum]::Parse($tzKindType, 'Beijing')
$tzLocal = [Enum]::Parse($tzKindType, 'Local')
$pacificTz = [TimeZoneInfo]::FindSystemTimeZoneById('Pacific Standard Time')

$aoeJanUtc = $dlHelper::ToUtcFromSourceZone([DateTime]::new(2027, 1, 14), 23, 59, $tzAoE, $pacificTz)
$aoeJanPacific = [TimeZoneInfo]::ConvertTime($aoeJanUtc, $pacificTz)
$aoeJanBeijing = $aoeJanUtc.ToOffset($chinaOffset)
if ($aoeJanPacific.ToString('yyyy-MM-dd HH:mm') -ne '2027-01-15 03:59') {
    throw "Expected 2027-01-14 23:59 AoE to equal 2027-01-15 03:59 PST, got $($aoeJanPacific.ToString('yyyy-MM-dd HH:mm'))"
}
if ($aoeJanBeijing.ToString('yyyy-MM-dd HH:mm') -ne '2027-01-15 19:59') {
    throw "Expected 2027-01-14 23:59 AoE to equal 2027-01-15 19:59 Beijing, got $($aoeJanBeijing.ToString('yyyy-MM-dd HH:mm'))"
}

$aoeMayUtc = $dlHelper::ToUtcFromSourceZone([DateTime]::new(2027, 5, 3), 23, 59, $tzAoE, $pacificTz)
$aoeMayPacific = [TimeZoneInfo]::ConvertTime($aoeMayUtc, $pacificTz)
if ($aoeMayPacific.ToString('yyyy-MM-dd HH:mm') -ne '2027-05-04 04:59') {
    throw "Expected 2027-05-03 23:59 AoE to equal 2027-05-04 04:59 PDT (DST), got $($aoeMayPacific.ToString('yyyy-MM-dd HH:mm'))"
}

$bjUtc = $dlHelper::ToUtcFromSourceZone([DateTime]::new(2027, 1, 15), 19, 59, $tzBeijing, $pacificTz)
if ($bjUtc -ne $aoeJanUtc) {
    throw 'Expected Beijing 2027-01-15 19:59 and AoE 2027-01-14 23:59 to map to the exact same UTC instant.'
}

$tzEastern = [Enum]::Parse($tzKindType, 'USEastern')
$tzUtc = [Enum]::Parse($tzKindType, 'UTC')
$tzTokyo = [Enum]::Parse($tzKindType, 'Tokyo')
$tzBrazil = [Enum]::Parse($tzKindType, 'Brazil')

$estWinUtc = $dlHelper::ToUtcFromSourceZone([DateTime]::new(2027, 1, 15), 12, 0, $tzEastern, $pacificTz)
if ($estWinUtc.ToString('yyyy-MM-dd HH:mm') -ne '2027-01-15 17:00') {
    throw "Expected 2027-01-15 12:00 EST (UTC-5) to equal 17:00 UTC, got $($estWinUtc.ToString('yyyy-MM-dd HH:mm'))"
}
$edtSumUtc = $dlHelper::ToUtcFromSourceZone([DateTime]::new(2027, 7, 15), 12, 0, $tzEastern, $pacificTz)
if ($edtSumUtc.ToString('yyyy-MM-dd HH:mm') -ne '2027-07-15 16:00') {
    throw "Expected 2027-07-15 12:00 EDT (UTC-4) to equal 16:00 UTC, got $($edtSumUtc.ToString('yyyy-MM-dd HH:mm'))"
}
$tokyoUtc = $dlHelper::ToUtcFromSourceZone([DateTime]::new(2027, 1, 15), 21, 0, $tzTokyo, $pacificTz)
$utcDirect = $dlHelper::ToUtcFromSourceZone([DateTime]::new(2027, 1, 15), 12, 0, $tzUtc, $pacificTz)
if ($tokyoUtc -ne $utcDirect) {
    throw 'Expected Tokyo 21:00 (UTC+9) to equal UTC 12:00.'
}
$rioUtc = $dlHelper::ToUtcFromSourceZone([DateTime]::new(2027, 8, 2), 17, 0, $tzBrazil, $pacificTz)
if ($rioUtc.ToString('yyyy-MM-dd HH:mm') -ne '2027-08-02 20:00') {
    throw "Expected Brazil/Rio 17:00 (UTC-3) to equal 20:00 UTC, got $($rioUtc.ToString('yyyy-MM-dd HH:mm'))"
}
if ($dlHelper::GetAllTimeZones().Length -lt 10) {
    throw 'Expected expanded timezone list.'
}

# Verify adaptive formatting and urgency thresholds
if ($dlHelper::FormatCompactBar([TimeSpan]::new(36, 4, 31, 0)) -ne '36d 04h') {
    throw 'Expected >24h compact bar format to be Xd XXh.'
}
if ($dlHelper::FormatCompactBar([TimeSpan]::new(0, 4, 31, 5)) -ne '04h 31m 05s') {
    throw 'Expected <24h compact bar format to include seconds.'
}
if ($dlHelper::FormatCompactBar([TimeSpan]::new(0, 0, 12, 9)) -ne '12m 09s') {
    throw 'Expected <1h compact bar format to be XXm XXs.'
}
if ($dlHelper::FormatDetailedHero([TimeSpan]::new(36, 4, 31, 0)) -ne '36d 04h 31m 00s') {
    throw 'Unexpected hero countdown formatting.'
}
if ($dlHelper::GetUrgency([TimeSpan]::FromDays(20)) -ne [Enum]::Parse($urgencyType, 'Normal') -or
    $dlHelper::GetUrgency([TimeSpan]::FromDays(7)) -ne [Enum]::Parse($urgencyType, 'Warning') -or
    $dlHelper::GetUrgency([TimeSpan]::FromHours(12)) -ne [Enum]::Parse($urgencyType, 'Critical')) {
    throw 'Unexpected deadline urgency classification.'
}

# Verify main window deadline footer visibility, auto rollover, pin precedence, and collapse when expired
$deadlineFooter = $cells[5]
$setDeadlinesMethod = $windowType.GetMethod('SetDeadlines', [Reflection.BindingFlags]'NonPublic, Instance')
$setShowMethod = $windowType.GetMethod('SetShowDeadlineBar', [Reflection.BindingFlags]'NonPublic, Instance')
$projListType = [System.Collections.Generic.List`1].MakeGenericType($projType)

$emptyList = [Activator]::CreateInstance($projListType)
$null = $setDeadlinesMethod.Invoke($window, @($emptyList, $false))
if ($deadlineFooter.Visibility -ne [System.Windows.Visibility]::Collapsed) {
    throw 'Expected deadline footer row to stay collapsed when no deadlines exist.'
}

$p1 = [Activator]::CreateInstance($projType)
$p1.Title = 'ICML 2027'
$p1.Subtitle = 'International Conference on Machine Learning'
$p1.Venue = 'Rio de Janeiro, Brazil'
$p1.IsPinned = $false
$mPast = [Activator]::CreateInstance($msType)
$mPast.Name = 'Abstract Submission'
$mPast.TargetUtc = [DateTimeOffset]::UtcNow.AddHours(-2)
$mPast.SourceTimeZone = $tzAoE
$mNext = [Activator]::CreateInstance($msType)
$mNext.Name = 'Paper Submission'
$mNext.TargetUtc = [DateTimeOffset]::UtcNow.AddDays(10).AddHours(3)
$mNext.SourceTimeZone = $tzAoE
$p1.Milestones.Add($mPast)
$p1.Milestones.Add($mNext)

$p2 = [Activator]::CreateInstance($projType)
$p2.Title = 'ACL 2027'
$p2.IsPinned = $true
$mFar = [Activator]::CreateInstance($msType)
$mFar.Name = 'Paper Submission'
$mFar.TargetUtc = [DateTimeOffset]::UtcNow.AddDays(40)
$mFar.SourceTimeZone = $tzBeijing
$p2.Milestones.Add($mFar)

$listWithOne = [Activator]::CreateInstance($projListType)
$listWithOne.Add($p1)
$null = $setShowMethod.Invoke($window, @($true, $false))
$null = $setDeadlinesMethod.Invoke($window, @($listWithOne, $false))
if ($deadlineFooter.Visibility -ne [System.Windows.Visibility]::Visible) {
    throw 'Expected deadline footer row to become visible when an active milestone exists.'
}
$dlDock = $deadlineFooter.Child
$dlLabelText = $dlDock.Children[1].Text
if ($dlLabelText -like '*⏳*') {
    throw "Expected hourglass prefix to be removed from compact deadline label, got '$dlLabelText'"
}
if ($dlLabelText -notlike '*ICML 2027*Paper*') {
    throw "Expected expired Abstract stage to roll over automatically to Paper Submission, got '$dlLabelText'"
}

# Pinned project should take priority over closer unpinned project
$listWithTwo = [Activator]::CreateInstance($projListType)
$listWithTwo.Add($p1)
$listWithTwo.Add($p2)
$null = $setDeadlinesMethod.Invoke($window, @($listWithTwo, $false))
$dlLabelPinned = $dlDock.Children[1].Text
if ($dlLabelPinned -notlike '*ACL 2027*') {
    throw "Expected pinned project ACL 2027 to override closer unpinned project, got '$dlLabelPinned'"
}

# Expired-only projects must auto-collapse the bar
$pExpired = [Activator]::CreateInstance($projType)
$pExpired.Title = 'Old Conf'
$mOld = [Activator]::CreateInstance($msType)
$mOld.Name = 'Deadline'
$mOld.TargetUtc = [DateTimeOffset]::UtcNow.AddDays(-1)
$mOld.SourceTimeZone = $tzLocal
$pExpired.Milestones.Add($mOld)
$expiredList = [Activator]::CreateInstance($projListType)
$expiredList.Add($pExpired)
$null = $setDeadlinesMethod.Invoke($window, @($expiredList, $false))
if ($deadlineFooter.Visibility -ne [System.Windows.Visibility]::Collapsed) {
    throw 'Expected deadline footer row to auto-collapse when all milestones are expired.'
}

# Verify DeadlineStore save & load round-trip on an isolated temp file
$tempStorePath = Join-Path ([IO.Path]::GetTempPath()) ("fc_deadlines_test_" + [Guid]::NewGuid().ToString('N') + ".ini")
try {
    $storeType::Save($tempStorePath, $listWithTwo)
    $reloaded = $storeType::Load($tempStorePath)
    if ($reloaded.Count -ne 2 -or $reloaded[0].Title -ne 'ICML 2027' -or $reloaded[0].Milestones.Count -ne 2 -or -not $reloaded[1].IsPinned) {
        throw 'DeadlineStore round-trip load/save mismatch.'
    }
}
finally {
    if (Test-Path -LiteralPath $tempStorePath) {
        Remove-Item -LiteralPath $tempStorePath -Force
    }
}

Write-Host 'Passed live-time, cross-midnight, nap alarm, chime synthesis, anti-speaker-leak, and deadline countdown checks.'
