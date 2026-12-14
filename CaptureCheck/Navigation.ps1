param([int]$ProcessId)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
$window = [Windows.Automation.AutomationElement]::FromHandle((Get-Process -Id $ProcessId).MainWindowHandle)
function Find-AppButton([string]$Name) {
    $condition = New-Object Windows.Automation.PropertyCondition([Windows.Automation.AutomationElement]::NameProperty,$Name)
    foreach ($i in 1..150) {
        $item = $window.FindFirst([Windows.Automation.TreeScope]::Descendants,$condition)
        if ($item -and $item.Current.IsEnabled) { return $item }
        Start-Sleep -Milliseconds 250
    }
    throw "Missing button $Name"
}
function Invoke-AppButton([string]$Name) {
    $item = Find-AppButton $Name
    $item.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()
}
Invoke-AppButton 'PC scan'
Invoke-AppButton 'Scan this PC'
$null = Find-AppButton 'Scan again'
Invoke-AppButton 'Benchmark'
$null = Find-AppButton 'Record Before'
Invoke-AppButton 'Intel PresentMon license'
$null = Find-AppButton 'Hide license'
Write-Output 'Verified scan completion, benchmark navigation and license panel'
