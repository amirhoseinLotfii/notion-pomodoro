param()

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationFramework, PresentationCore, WindowsBase

$script:ConfigDir = Join-Path $env:APPDATA 'NotionPomodoro'
$script:ConfigPath = Join-Path $script:ConfigDir 'settings.json'
$script:StatePath = Join-Path $script:ConfigDir 'timer-state.json'
$script:ApiRoot = 'https://api.notion.com/v1'
$script:ApiVersion = '2026-03-11'
$script:Sources = @{
    Assignments = 'a8fa9c9f-e85c-4603-9ec4-22ab9ad621ee'
    Tasks = '8825d6d6-ce44-443d-a2b9-d71f9b2e5bf9'
    Sessions = '87f156ae-7937-4fbe-9301-103c7dfb57a7'
    Allocations = '96d650f3-0672-46da-96e1-559fc25546c1'
}
$script:Config = [pscustomobject]@{ FocusMinutes = 25; BreakMinutes = 5; Token = '' }
$script:Current = $null
$script:Assignments = @()
$script:Remaining = 0
$script:EndAt = $null
$script:Tick = [System.Windows.Threading.DispatcherTimer]::new()
$script:Tick.Interval = [TimeSpan]::FromSeconds(1)

function Read-Config {
    if (-not (Test-Path -LiteralPath $script:ConfigPath)) { return }
    $saved = Get-Content -LiteralPath $script:ConfigPath -Raw | ConvertFrom-Json
    if ($saved.FocusMinutes) { $script:Config.FocusMinutes = [int]$saved.FocusMinutes }
    if ($saved.BreakMinutes) { $script:Config.BreakMinutes = [int]$saved.BreakMinutes }
    if ($saved.Token) { $script:Config.Token = $saved.Token }
}

function Save-Config {
    if (-not (Test-Path -LiteralPath $script:ConfigDir)) { New-Item -ItemType Directory -Path $script:ConfigDir | Out-Null }
    $payload = [ordered]@{
        FocusMinutes = [int]$script:FocusBox.Text
        BreakMinutes = [int]$script:BreakBox.Text
        Token = $script:Config.Token
    }
    $payload | ConvertTo-Json | Set-Content -LiteralPath $script:ConfigPath -Encoding utf8
}

function Get-TokenPlainText {
    if (-not $script:Config.Token) { return '' }
    $secure = ConvertTo-SecureString $script:Config.Token
    $ptr = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($secure)
    try { [Runtime.InteropServices.Marshal]::PtrToStringBSTR($ptr) }
    finally { [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($ptr) }
}

function Invoke-NotionApi([string]$Method, [string]$Path, $Body = $null) {
    $token = Get-TokenPlainText
    if (-not $token) { throw 'اول توکن اتصال Notion را در تنظیمات وارد کنید.' }
    $headers = @{ Authorization = "Bearer $token"; 'Notion-Version' = $script:ApiVersion; 'Content-Type' = 'application/json' }
    $uri = "$($script:ApiRoot)/$Path"
    if ($null -eq $Body) { return Invoke-RestMethod -Method $Method -Uri $uri -Headers $headers -TimeoutSec 30 }
    $json = $Body | ConvertTo-Json -Depth 30 -Compress
    Invoke-RestMethod -Method $Method -Uri $uri -Headers $headers -Body $json -TimeoutSec 30
}

function Get-PlainTitle($Page) {
    $titleProperty = $Page.properties.PSObject.Properties | Where-Object { $_.Value.type -eq 'title' } | Select-Object -First 1
    if (-not $titleProperty) { return '(بدون عنوان)' }
    (($titleProperty.Value.title | ForEach-Object { $_.plain_text }) -join '')
}

function Get-RelationIds($Property) {
    if (-not $Property -or $Property.type -ne 'relation') { return @() }
    @($Property.relation | ForEach-Object { $_.id })
}

function Get-NotionPage([string]$Id) { Invoke-NotionApi GET "pages/$Id" }

function Get-ActiveAssignments {
    $items = @()
    $cursor = $null
    do {
        $body = @{ page_size = 100 }
        if ($cursor) { $body.start_cursor = $cursor }
        $response = Invoke-NotionApi POST "data_sources/$($script:Sources.Assignments)/query" $body
        foreach ($page in $response.results) {
            $p = $page.properties
            $statusName = if ($p.Status.select.name) { $p.Status.select.name } else { $p.Status.status.name }
            if ($p.Archived.checkbox -or $statusName -in @('Done','Cancelled')) { continue }
            $taskIds = Get-RelationIds $p.Task
            if (-not $taskIds.Count) { continue }
            $task = Get-NotionPage $taskIds[0]
            $taskName = Get-PlainTitle $task
            $subtaskNames = @()
            foreach ($childId in (Get-RelationIds $task.properties.Subtasks)) {
                try { $subtaskNames += Get-PlainTitle (Get-NotionPage $childId) } catch { }
            }
            $projectIds = Get-RelationIds $p.Project
            $items += [pscustomobject]@{
                Id = $page.id; Name = $taskName; AssignmentName = Get-PlainTitle $page
                ProjectId = if ($projectIds.Count) { $projectIds[0] } else { $null }
                Display = if ($subtaskNames.Count) { "$taskName  ·  زیرتسک‌ها: $($subtaskNames -join '، ')" } else { $taskName }
            }
        }
        $cursor = if ($response.has_more) { $response.next_cursor } else { $null }
    } while ($cursor)
    $items
}

function New-Page([string]$SourceId, [hashtable]$Properties) {
    Invoke-NotionApi POST 'pages' @{ parent = @{ type = 'data_source_id'; data_source_id = $SourceId }; properties = $Properties }
}

function Set-PageProperties([string]$PageId, [hashtable]$Properties) {
    Invoke-NotionApi PATCH "pages/$PageId" @{ properties = $Properties }
}

function Start-Period([ValidateSet('Pomodoro Focus','Pomodoro Break')][string]$Type, $Assignment) {
    $minutes = if ($Type -eq 'Pomodoro Focus') { [int]$script:FocusBox.Text } else { [int]$script:BreakBox.Text }
    if ($minutes -lt 1 -or $minutes -gt 240) { throw 'مدت باید بین ۱ تا ۲۴۰ دقیقه باشد.' }
    $start = [DateTimeOffset]::Now
    $name = if ($Type -eq 'Pomodoro Focus') { "Focus · $($Assignment.Name) · $($start.ToString('yyyy-MM-dd HH:mm'))" } else { "Break · $($start.ToString('yyyy-MM-dd HH:mm'))" }
    $sessionProperties = @{
        Name = @{ title = @(@{ text = @{ content = $name } }) }
        'Session Type' = @{ select = @{ name = $Type } }
        Status = @{ select = @{ name = 'Running' } }
        'Data Mode' = @{ select = @{ name = 'Test' } }
        'Started At' = @{ date = @{ start = $start.ToString('o') } }
        'Goal minutes' = @{ number = $minutes }
        'Time Zone' = @{ rich_text = @(@{ text = @{ content = 'Asia/Tehran' } }) }
    }
    $session = New-Page $script:Sources.Sessions $sessionProperties
    $kind = if ($Type -eq 'Pomodoro Focus') { 'Focus' } else { 'Break' }
    $allocationProperties = @{
        Name = @{ title = @(@{ text = @{ content = "$kind · $($start.ToString('yyyy-MM-dd HH:mm'))" } }) }
        'Allocation Kind' = @{ select = @{ name = $kind } }
        Minutes = @{ number = $minutes }
        Session = @{ relation = @(@{ id = $session.id }) }
        'Data Mode' = @{ select = @{ name = 'Test' } }
        Verification = @{ select = @{ name = 'Pending' } }
    }
    if ($Type -eq 'Pomodoro Focus') { $allocationProperties['Task Assignment'] = @{ relation = @(@{ id = $Assignment.Id }) } }
    if ($Assignment.ProjectId) { $allocationProperties.Project = @{ relation = @(@{ id = $Assignment.ProjectId }) } }
    try { $allocation = New-Page $script:Sources.Allocations $allocationProperties }
    catch {
        try { Set-PageProperties $session.id @{ Status = @{ select = @{ name = 'Voided' } }; 'Ended At' = @{ date = @{ start = [DateTimeOffset]::Now.ToString('o') } } } | Out-Null } catch { }
        throw
    }
    $script:Current = [pscustomobject]@{ Type = $Type; Assignment = $Assignment; SessionId = $session.id; AllocationId = $allocation.id; Started = $start.ToString('o'); GoalMinutes = $minutes; PausedSeconds = 0.0; PausedAt = $null }
    $script:Remaining = $minutes * 60
    $script:EndAt = [DateTimeOffset]::Now.AddSeconds($script:Remaining)
    Save-RunState
    $script:Tick.Start()
    Update-Display
}

function Save-RunState {
    if (-not (Test-Path -LiteralPath $script:ConfigDir)) { New-Item -ItemType Directory -Path $script:ConfigDir | Out-Null }
    if ($script:Current) {
        @{ Current = $script:Current; Remaining = $script:Remaining; EndAt = if ($script:EndAt) { $script:EndAt.ToString('o') } else { $null }; Paused = -not $script:Tick.IsEnabled } | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath $script:StatePath -Encoding utf8
    } elseif (Test-Path -LiteralPath $script:StatePath) { Remove-Item -LiteralPath $script:StatePath }
}

function Finish-Period([bool]$Voided = $false) {
    if (-not $script:Current) { return }
    $now = [DateTimeOffset]::Now
    $elapsed = [Math]::Max(0, ($now - [DateTimeOffset]::Parse($script:Current.Started)).TotalMinutes)
    $pausedSeconds = [double]$script:Current.PausedSeconds
    if (-not $script:Tick.IsEnabled -and $script:Current.PausedAt) { $pausedSeconds += ($now - [DateTimeOffset]::Parse($script:Current.PausedAt)).TotalSeconds }
    $active = [Math]::Max(0, $elapsed - ($pausedSeconds / 60))
    $minutes = [Math]::Round($active, 2)
    $status = if ($Voided) { 'Voided' } else { 'Completed' }
    Set-PageProperties $script:Current.SessionId @{
        Status = @{ select = @{ name = $status } }
        'Ended At' = @{ date = @{ start = $now.ToString('o') } }
        'Active minutes' = @{ number = $minutes }
    } | Out-Null
    Set-PageProperties $script:Current.AllocationId @{ Minutes = @{ number = $minutes } } | Out-Null
    $script:Tick.Stop(); $script:Current = $null; $script:Remaining = 0; $script:EndAt = $null
    Save-RunState
    Update-Display
    if (-not $Voided) {
        [System.Media.SystemSounds]::Exclamation.Play()
        [System.Windows.MessageBox]::Show('زمان این بازه تمام شد. نشست در حالت Test در نوشن ثبت شد.','پومودورو') | Out-Null
    }
}

function Update-Display {
    $isRunning = [bool]$script:Current
    $script:StartFocus.IsEnabled = -not $isRunning; $script:StartBreak.IsEnabled = -not $isRunning
    $script:TaskPicker.IsEnabled = -not $isRunning; $script:LoadButton.IsEnabled = -not $isRunning
    $script:FocusBox.IsEnabled = -not $isRunning; $script:BreakBox.IsEnabled = -not $isRunning
    if (-not $script:Current) { $script:Clock.Text = '{0:00}:00' -f [int]$script:FocusBox.Text; $script:StateLabel.Text = 'آماده'; $script:StopButton.IsEnabled = $false; $script:PauseButton.IsEnabled = $false; $script:SkipButton.IsEnabled = $false; return }
    $mins = [Math]::Floor($script:Remaining / 60); $secs = [int]($script:Remaining % 60)
    $script:Clock.Text = '{0:00}:{1:00}' -f $mins,$secs
    $kind = if ($script:Current.Type -eq 'Pomodoro Focus') { 'تمرکز' } else { 'استراحت' }
    $pauseLabel = if ($script:Tick.IsEnabled) { 'در حال اجرا' } else { 'مکث' }
    $script:StateLabel.Text = "$kind · $pauseLabel"
    $script:StopButton.IsEnabled = $true; $script:PauseButton.IsEnabled = $true; $script:SkipButton.IsEnabled = $true
    $script:PauseButton.Content = if ($script:Tick.IsEnabled) { 'مکث' } else { 'ادامه' }
}

function Restore-RunState {
    if (-not (Test-Path -LiteralPath $script:StatePath)) { return }
    try {
        $saved = Get-Content -LiteralPath $script:StatePath -Raw | ConvertFrom-Json
        if (-not $saved.Current -or -not $saved.Current.SessionId -or -not $saved.Current.AllocationId) { return }
        $script:Current = $saved.Current
        $script:Assignments = @(Get-ActiveAssignments)
        $script:TaskPicker.ItemsSource = $script:Assignments
        $storedAssignmentId = $script:Current.Assignment.Id
        if ($storedAssignmentId) {
            $selected = $script:Assignments | Where-Object Id -eq $storedAssignmentId | Select-Object -First 1
            if ($selected) { $script:TaskPicker.SelectedItem = $selected }
        }
        if ($saved.Paused) {
            $script:Remaining = [int]$saved.Remaining
            $script:EndAt = $null
        } else {
            $script:EndAt = [DateTimeOffset]::Parse($saved.EndAt)
            $script:Remaining = [Math]::Max(0,[int][Math]::Ceiling(($script:EndAt-[DateTimeOffset]::Now).TotalSeconds))
            if ($script:Remaining -gt 0) { $script:Tick.Start() }
            else { Finish-Period }
        }
        $script:StatusText.Text = 'نشست نیمه‌تمام از اجرای قبلی بازیابی شد.'
    } catch { $script:StatusText.Text = "بازیابی تایمر ناموفق بود: $($_.Exception.Message)"; Update-Display }
}

Read-Config
$xaml = @'
<Window xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" Title="تایمر پومودورو نوشن" Height="590" Width="520" MinHeight="520" MinWidth="460" WindowStartupLocation="CenterScreen" FlowDirection="RightToLeft" Background="#F4F5F7" FontFamily="Segoe UI">
 <Grid Margin="18"><Grid.RowDefinitions><RowDefinition Height="Auto"/><RowDefinition Height="Auto"/><RowDefinition Height="*"/><RowDefinition Height="Auto"/></Grid.RowDefinitions>
  <StackPanel Grid.Row="0"><TextBlock Text="تمرکز با تسک‌های نوشن" FontSize="23" FontWeight="Bold" Foreground="#172033"/><TextBlock Text="ثبت جلسه‌ها در دیتابیس‌های موجود · حالت Test" Margin="0,4,0,0" Foreground="#596579"/></StackPanel>
  <Border Grid.Row="1" Margin="0,16,0,12" Padding="12" CornerRadius="10" Background="White"><Grid><Grid.ColumnDefinitions><ColumnDefinition Width="*"/><ColumnDefinition Width="90"/><ColumnDefinition Width="90"/><ColumnDefinition Width="Auto"/></Grid.ColumnDefinitions>
   <StackPanel Grid.Column="0"><TextBlock Text="تسک / واگذاری" Margin="0,0,0,5"/><ComboBox x:Name="TaskPicker" Height="34" DisplayMemberPath="Display"/></StackPanel>
   <StackPanel Grid.Column="1" Margin="8,0,0,0"><TextBlock Text="تمرکز (دقیقه)" Margin="0,0,0,5"/><TextBox x:Name="FocusBox" Height="34" Text="25" VerticalContentAlignment="Center"/></StackPanel>
   <StackPanel Grid.Column="2" Margin="8,0,0,0"><TextBlock Text="استراحت" Margin="0,0,0,5"/><TextBox x:Name="BreakBox" Height="34" Text="5" VerticalContentAlignment="Center"/></StackPanel>
   <Button x:Name="LoadButton" Grid.Column="3" Content="بارگذاری" Height="34" Margin="8,21,0,0" Padding="12,0"/>
  </Grid></Border>
  <Border Grid.Row="2" CornerRadius="14" Background="White" Padding="20"><StackPanel VerticalAlignment="Center" HorizontalAlignment="Center">
   <TextBlock x:Name="StateLabel" Text="آماده" FontSize="17" Foreground="#596579" HorizontalAlignment="Center"/>
   <TextBlock x:Name="Clock" Text="25:00" FontSize="72" FontWeight="SemiBold" Foreground="#172033" Margin="0,8,0,18" HorizontalAlignment="Center"/>
   <StackPanel Orientation="Horizontal" HorizontalAlignment="Center"><Button x:Name="StartFocus" Content="شروع تمرکز" MinWidth="110" Height="40" Margin="4" Padding="14,0"/><Button x:Name="StartBreak" Content="شروع استراحت" MinWidth="110" Height="40" Margin="4" Padding="14,0"/><Button x:Name="PauseButton" Content="مکث" MinWidth="75" Height="40" Margin="4" Padding="12,0" IsEnabled="False"/><Button x:Name="StopButton" Content="پایان" MinWidth="75" Height="40" Margin="4" Padding="12,0" IsEnabled="False"/><Button x:Name="SkipButton" Content="ردکردن»" MinWidth="75" Height="40" Margin="4" Padding="12,0" IsEnabled="False"/></StackPanel>
   <TextBlock Text="با توقف، زمان واقعی سپری‌شده در نشست ثبت می‌شود." Foreground="#7A8495" Margin="0,16,0,0" HorizontalAlignment="Center"/>
  </StackPanel></Border>
  <DockPanel Grid.Row="3" Margin="2,12,2,0"><TextBlock x:Name="StatusText" Text="برای اتصال، توکن داخلی Notion را تنظیم کنید." Foreground="#596579" VerticalAlignment="Center"/><Button x:Name="SettingsButton" Content="تنظیم توکن" DockPanel.Dock="Left" Padding="12,6"/></DockPanel>
 </Grid>
</Window>
'@
$reader = [System.Xml.XmlNodeReader]::new([xml]$xaml)
$window = [Windows.Markup.XamlReader]::Load($reader)
foreach ($name in @('TaskPicker','FocusBox','BreakBox','LoadButton','Clock','StateLabel','StartFocus','StartBreak','PauseButton','StopButton','SkipButton','SettingsButton','StatusText')) { Set-Variable -Scope Script -Name $name -Value $window.FindName($name) }
$script:FocusBox.Text = [string]$script:Config.FocusMinutes; $script:BreakBox.Text = [string]$script:Config.BreakMinutes
$script:Clock.Text = '{0:00}:00' -f [int]$script:Config.FocusMinutes
$script:Tick.add_Tick({
    $script:Remaining = [Math]::Max(0, [int][Math]::Ceiling(($script:EndAt - [DateTimeOffset]::Now).TotalSeconds))
    Update-Display
    if ($script:Remaining -le 0) { try { Finish-Period } catch { $script:StatusText.Text = "خطا هنگام ثبت پایان نشست: $($_.Exception.Message)"; $script:Tick.Stop() } }
})
$script:LoadButton.add_Click({ try { $script:StatusText.Text = 'در حال بارگذاری تسک‌ها...'; $script:Assignments = @(Get-ActiveAssignments); $script:TaskPicker.ItemsSource = $script:Assignments; if ($script:Assignments.Count) { $script:TaskPicker.SelectedIndex = 0 }; $script:StatusText.Text = "$($script:Assignments.Count) تسک قابل انتخاب بارگذاری شد." } catch { $script:StatusText.Text = "خطا: $($_.Exception.Message)" } })
$script:SettingsButton.add_Click({
    $dialog = [System.Windows.Controls.PasswordBox]::new(); $dialog.Password = Get-TokenPlainText
    $panel = [System.Windows.Controls.StackPanel]::new(); $panel.Margin = [System.Windows.Thickness]::new(12)
    $label = [System.Windows.Controls.TextBlock]::new(); $label.Text='توکن Internal Connection را وارد کنید:'; $label.Margin=[System.Windows.Thickness]::new(0,0,0,8)
    $buttons = [System.Windows.Controls.StackPanel]::new(); $buttons.Orientation='Horizontal'; $buttons.HorizontalAlignment='Right'; $buttons.Margin=[System.Windows.Thickness]::new(0,12,0,0)
    $save = [System.Windows.Controls.Button]::new(); $save.Content='ذخیره'; $save.Padding=[System.Windows.Thickness]::new(14,6,14,6); $save.IsDefault=$true
    $cancel = [System.Windows.Controls.Button]::new(); $cancel.Content='انصراف'; $cancel.Padding=[System.Windows.Thickness]::new(14,6,14,6); $cancel.Margin=[System.Windows.Thickness]::new(8,0,0,0); $cancel.IsCancel=$true
    $buttons.Children.Add($save) | Out-Null; $buttons.Children.Add($cancel) | Out-Null
    $panel.Children.Add($label) | Out-Null; $panel.Children.Add($dialog) | Out-Null; $panel.Children.Add($buttons) | Out-Null
    $dialogWindow = [System.Windows.Window]::new(); $dialogWindow.Title='اتصال نوشن'; $dialogWindow.Width=390; $dialogWindow.Height=180; $dialogWindow.Content=$panel; $dialogWindow.Owner=$window; $dialogWindow.WindowStartupLocation='CenterOwner'
    $save.Tag = $dialogWindow
    $save.add_Click({ param($sender,$eventArgs) $sender.Tag.DialogResult=$true; $sender.Tag.Close() })
    if ($dialogWindow.ShowDialog()) { $script:Config.Token = ConvertTo-SecureString $dialog.Password -AsPlainText -Force | ConvertFrom-SecureString; Save-Config; $script:StatusText.Text='توکن به‌صورت رمزنگاری‌شده در همین ویندوز ذخیره شد.' }
})
$script:StartFocus.add_Click({ try { if (-not $script:TaskPicker.SelectedItem) { throw 'ابتدا یک Assignment انتخاب کنید.' }; Save-Config; Start-Period 'Pomodoro Focus' $script:TaskPicker.SelectedItem } catch { [System.Windows.MessageBox]::Show($_.Exception.Message,'خطا') | Out-Null } })
$script:StartBreak.add_Click({ try { Save-Config; Start-Period 'Pomodoro Break' $script:TaskPicker.SelectedItem } catch { [System.Windows.MessageBox]::Show($_.Exception.Message,'خطا') | Out-Null } })
$script:FocusBox.add_TextChanged({ if (-not $script:Current -and $script:FocusBox.Text -match '^\d+$') { $m=[int]$script:FocusBox.Text; if ($m -ge 1 -and $m -le 240) { $script:Clock.Text='{0:00}:00' -f $m } } })
$script:PauseButton.add_Click({
    if ($script:Tick.IsEnabled) { $script:Remaining=[Math]::Max(0,[int][Math]::Ceiling(($script:EndAt-[DateTimeOffset]::Now).TotalSeconds)); $script:Tick.Stop(); $script:Current.PausedAt=[DateTimeOffset]::Now.ToString('o') }
    else { if ($script:Current.PausedAt) { $script:Current.PausedSeconds += ([DateTimeOffset]::Now-[DateTimeOffset]::Parse($script:Current.PausedAt)).TotalSeconds; $script:Current.PausedAt=$null }; $script:EndAt=[DateTimeOffset]::Now.AddSeconds($script:Remaining); $script:Tick.Start() }
    Save-RunState; Update-Display
})
$script:StopButton.add_Click({ try { Finish-Period } catch { $script:StatusText.Text="خطا هنگام ثبت نشست: $($_.Exception.Message)" } })
$script:SkipButton.add_Click({ try { Finish-Period $true } catch { $script:StatusText.Text="خطا هنگام ردکردن نشست: $($_.Exception.Message)" } })
$window.add_Closing({
    if ($script:Current -and $script:Tick.IsEnabled) {
        $script:Remaining = [Math]::Max(0,[int][Math]::Ceiling(($script:EndAt-[DateTimeOffset]::Now).TotalSeconds))
        $script:Tick.Stop(); $script:Current.PausedAt=[DateTimeOffset]::Now.ToString('o'); Save-RunState
    }
})
$script:window = $window
Update-Display
Restore-RunState
$window.ShowDialog() | Out-Null
