param(
    [ValidateSet('All', 'Branding', 'Status', 'DirectCursor', 'Recorder', 'Correction', 'Settings', 'Visual', 'Game')]
    [string[]]$Section = @('All')
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName System.Drawing
Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public static class HeimdallWindowIconProbe {
    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    public static extern IntPtr SendMessage(IntPtr window, uint message, IntPtr kind, IntPtr data);
}
'@

if (Get-Process -Name 'EyeTrackerMouse' -ErrorAction SilentlyContinue) {
    throw 'Close any running EyeTrackerMouse instance before running this test.'
}

$exe = Join-Path $PSScriptRoot '..\bin\Release\net11.0-windows\EyeTrackerMouse.exe'
if (-not (Test-Path -LiteralPath $exe)) {
    throw 'Build EyeTrackerMouse in Release configuration before running this test.'
}

function Find-Control($root, $property, $value, $controlType) {
    $conditions = @(
        [System.Windows.Automation.PropertyCondition]::new($property, $value)
        [System.Windows.Automation.PropertyCondition]::new(
            [System.Windows.Automation.AutomationElement]::ControlTypeProperty, $controlType)
    )
    $element = $root.FindFirst(
        [System.Windows.Automation.TreeScope]::Descendants,
        [System.Windows.Automation.AndCondition]::new($conditions))
    if ($null -eq $element) { throw "Control not found: $value" }
    return $element
}

function Select-Control($element) {
    $pattern = $element.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern)
    $pattern.Select()
}

function Test-Section($name) {
    return 'All' -in $Section -or $name -in $Section
}

function Assert-Selected($element, $label) {
    $pattern = $element.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern)
    if (-not $pattern.Current.IsSelected) { throw "Not selected: $label" }
}

function Assert-CursorPaused($root) {
    $buttons = $root.FindAll(
        [System.Windows.Automation.TreeScope]::Descendants,
        [System.Windows.Automation.PropertyCondition]::new(
            [System.Windows.Automation.AutomationElement]::ControlTypeProperty,
            [System.Windows.Automation.ControlType]::Button))
    if (-not ($buttons | Where-Object { $_.Current.Name -like 'Enable cursor control (*)' })) {
        throw 'Cursor control is not shown as paused.'
    }
}

function Assert-FocusLayoutStable($target, $neighbour, $focusAway) {
    $focusAway.SetFocus()
    Start-Sleep -Milliseconds 150
    $before = $target.Current.BoundingRectangle
    $neighbourBefore = $neighbour.Current.BoundingRectangle
    $target.SetFocus()
    Start-Sleep -Milliseconds 150
    if (-not $target.Current.HasKeyboardFocus) { throw 'Could not focus the button for the layout test.' }
    $after = $target.Current.BoundingRectangle
    $neighbourAfter = $neighbour.Current.BoundingRectangle
    foreach ($property in @('X', 'Y', 'Width', 'Height')) {
        if ([Math]::Abs($before.$property - $after.$property) -gt 0.1 -or
            [Math]::Abs($neighbourBefore.$property - $neighbourAfter.$property) -gt 0.1) {
            throw "Button focus moved or resized the layout ($property)."
        }
    }
}

function Assert-HeimdallIcon($icon, $label) {
    $bitmap = $icon.ToBitmap()
    try {
        $gold = 0
        for ($y = 0; $y -lt $bitmap.Height; $y++) {
            for ($x = 0; $x -lt $bitmap.Width; $x++) {
                $pixel = $bitmap.GetPixel($x, $y)
                if ($pixel.A -gt 100 -and $pixel.R -gt 140 -and $pixel.G -gt 100 -and
                    $pixel.B -lt 140 -and $pixel.R -gt $pixel.B * 1.3) { $gold++ }
            }
        }
        if ($gold -lt 3) { throw "$label does not contain the Heimdall logo." }
    } finally { $bitmap.Dispose() }
}

function Get-ColourDialog($processId) {
    $condition = [System.Windows.Automation.AndCondition]::new(
        [System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::ProcessIdProperty, $processId),
        [System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::NameProperty, 'Select colour'),
        [System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::Window))
    return [System.Windows.Automation.AutomationElement]::RootElement.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $condition)
}

function Wait-ColourDialog($processId, $visible) {
    $deadline = (Get-Date).AddSeconds(10)
    do {
        $dialog = Get-ColourDialog $processId
        if (($null -ne $dialog) -eq $visible) { return $dialog }
        Start-Sleep -Milliseconds 100
    } while ((Get-Date) -lt $deadline)
    throw "Colour dialog visibility did not become $visible."
}

function Open-ColourDialog($root, $processId, $buttonId) {
    $button = Find-Control $root ([System.Windows.Automation.AutomationElement]::AutomationIdProperty) $buttonId ([System.Windows.Automation.ControlType]::Button)
    $button.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
    return Wait-ColourDialog $processId $true
}

function Wait-ProfileSaveDialog($processId) {
    $condition = [System.Windows.Automation.AndCondition]::new(
        [System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::ProcessIdProperty, $processId),
        [System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::NameProperty, 'Save visual profile'),
        [System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::Window))
    $deadline = (Get-Date).AddSeconds(10)
    do {
        $dialog = [System.Windows.Automation.AutomationElement]::RootElement.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $condition)
        if ($null -ne $dialog) { return $dialog }
        Start-Sleep -Milliseconds 100
    } while ((Get-Date) -lt $deadline)
    throw 'Visual profile save dialog did not appear.'
}

if (Test-Section 'Branding') {
    $exeIcon = [System.Drawing.Icon]::ExtractAssociatedIcon($exe)
    if ($null -eq $exeIcon) { throw 'Executable icon is missing.' }
    try { Assert-HeimdallIcon $exeIcon 'Executable icon' } finally { $exeIcon.Dispose() }
}

$process = Start-Process -FilePath $exe -PassThru
try {
    $deadline = (Get-Date).AddSeconds(20)
    do {
        Start-Sleep -Milliseconds 250
        $process.Refresh()
        if ($process.HasExited) { throw "App exited early: $($process.ExitCode)" }
    } while ($process.MainWindowHandle -eq 0 -and (Get-Date) -lt $deadline)
    if ($process.MainWindowHandle -eq 0) { throw 'WPF window did not appear.' }

    $root = [System.Windows.Automation.AutomationElement]::FromHandle($process.MainWindowHandle)
    $nav = Find-Control $root ([System.Windows.Automation.AutomationElement]::AutomationIdProperty) 'StatusNav' ([System.Windows.Automation.ControlType]::RadioButton)
    while (-not $nav.Current.IsEnabled -and (Get-Date) -lt $deadline) {
        Start-Sleep -Milliseconds 250
    }
    if (-not $nav.Current.IsEnabled) { throw 'WPF status initialization did not complete.' }
    if (Test-Section 'Branding') {
        $logo = Find-Control $root ([System.Windows.Automation.AutomationElement]::AutomationIdProperty) 'BrandLogo' ([System.Windows.Automation.ControlType]::Image)
        if ($logo.Current.BoundingRectangle.Width -le 0) { throw 'Navigation logo is not visible.' }
        foreach ($kind in @(0, 1)) {
            $handle = [HeimdallWindowIconProbe]::SendMessage($process.MainWindowHandle, 0x7f, [IntPtr]$kind, [IntPtr]::Zero)
            if ($handle -eq [IntPtr]::Zero) { throw "Window icon $kind is missing." }
            $icon = [System.Drawing.Icon]::FromHandle($handle)
            try { Assert-HeimdallIcon $icon "Window icon $kind" } finally { $icon.Dispose() }
        }
    }
    if (Test-Section 'Status') {
        $cursorState = Find-Control $root ([System.Windows.Automation.AutomationElement]::AutomationIdProperty) 'CursorStateText' ([System.Windows.Automation.ControlType]::Text)
        if ($cursorState.Current.Name -ne 'Paused') { throw 'Status dashboard does not show the paused cursor.' }
        $gazeState = Find-Control $root ([System.Windows.Automation.AutomationElement]::AutomationIdProperty) 'GazeStateText' ([System.Windows.Automation.ControlType]::Text)
        if ($gazeState.Current.Name -notin @('Receiving', 'No fresh gaze')) { throw 'Gaze status is missing or invalid.' }
        $tracking = Find-Control $root ([System.Windows.Automation.AutomationElement]::AutomationIdProperty) 'TrackingText' ([System.Windows.Automation.ControlType]::Text)
        if ([string]::IsNullOrWhiteSpace($tracking.Current.Name)) { throw 'Tracking status is empty.' }
        Assert-Selected $nav 'Status navigation'
    }
    if (Test-Section 'DirectCursor') {
        $directNav = Find-Control $root ([System.Windows.Automation.AutomationElement]::AutomationIdProperty) 'DirectCursorNav' ([System.Windows.Automation.ControlType]::RadioButton)
        Select-Control $directNav
        Assert-Selected $directNav 'Direct Cursor Control navigation'
        Assert-CursorPaused $root
        $reconnect = Find-Control $root ([System.Windows.Automation.AutomationElement]::AutomationIdProperty) 'ReconnectButton' ([System.Windows.Automation.ControlType]::Button)
        if (-not $reconnect.Current.IsEnabled) { throw 'Reconnect is unexpectedly disabled.' }
        $reconnect.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
        Assert-CursorPaused $root
        $hold = Find-Control $root ([System.Windows.Automation.AutomationElement]::AutomationIdProperty) 'HoldMode' ([System.Windows.Automation.ControlType]::RadioButton)
        Select-Control $hold
        Assert-Selected $hold 'Hold mode'
        Select-Control $nav
        Select-Control $directNav
        Assert-Selected $hold 'Hold mode after navigation'
        $continuous = Find-Control $root ([System.Windows.Automation.AutomationElement]::AutomationIdProperty) 'ContinuousMode' ([System.Windows.Automation.ControlType]::RadioButton)
        Select-Control $continuous
        Assert-Selected $continuous 'Continuous mode'
        Assert-CursorPaused $root
    }

    if (Test-Section 'Recorder') {
        $recorderNav = Find-Control $root ([System.Windows.Automation.AutomationElement]::AutomationIdProperty) 'RecorderNav' ([System.Windows.Automation.ControlType]::RadioButton)
        Select-Control $recorderNav
        $folder = Find-Control $root ([System.Windows.Automation.AutomationElement]::AutomationIdProperty) 'RecordingFolder' ([System.Windows.Automation.ControlType]::Edit)
        $folderValue = $folder.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern)
        $originalFolder = $folderValue.Current.Value
        $testFolder = Join-Path $env:TEMP 'heimdall-recorder-test-only'
        $folderValue.SetValue($testFolder)
        $includeGame = Find-Control $root ([System.Windows.Automation.AutomationElement]::AutomationIdProperty) 'IncludeGame' ([System.Windows.Automation.ControlType]::CheckBox)
        $gameToggle = $includeGame.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern)
        if ($gameToggle.Current.ToggleState -ne [System.Windows.Automation.ToggleState]::On) { throw 'Game recording should be selected initially.' }
        $gameToggle.Toggle()
        $drift = Find-Control $root ([System.Windows.Automation.AutomationElement]::AutomationIdProperty) 'DriftVariant' ([System.Windows.Automation.ControlType]::ComboBox)
        if (-not $drift.Current.IsEnabled) { throw 'Drift selection is unexpectedly disabled.' }
        $stop = Find-Control $root ([System.Windows.Automation.AutomationElement]::AutomationIdProperty) 'StopRecordingButton' ([System.Windows.Automation.ControlType]::Button)
        if ($stop.Current.IsEnabled) { throw 'Stop recording is enabled without an active recording.' }
        Select-Control $nav
        Select-Control $recorderNav
        $folder = Find-Control $root ([System.Windows.Automation.AutomationElement]::AutomationIdProperty) 'RecordingFolder' ([System.Windows.Automation.ControlType]::Edit)
        $folderValue = $folder.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern)
        if ($folderValue.Current.Value -ne $testFolder) { throw 'Recorder folder was not retained across navigation.' }
        $folderValue.SetValue($originalFolder)
        $includeGame = Find-Control $root ([System.Windows.Automation.AutomationElement]::AutomationIdProperty) 'IncludeGame' ([System.Windows.Automation.ControlType]::CheckBox)
        $gameToggle = $includeGame.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern)
        if ($gameToggle.Current.ToggleState -ne [System.Windows.Automation.ToggleState]::Off) { throw 'Game recording selection was not retained.' }
        $gameToggle.Toggle()
    }
    if (Test-Section 'Correction') {
        $correctionNav = Find-Control $root ([System.Windows.Automation.AutomationElement]::AutomationIdProperty) 'CorrectionNav' ([System.Windows.Automation.ControlType]::RadioButton)
        Select-Control $correctionNav
        $calibrated = Find-Control $root ([System.Windows.Automation.AutomationElement]::AutomationIdProperty) 'CalibratedCorrection' ([System.Windows.Automation.ControlType]::RadioButton)
        Select-Control $calibrated
        $strength = Find-Control $root ([System.Windows.Automation.AutomationElement]::AutomationIdProperty) 'StrengthXSlider' ([System.Windows.Automation.ControlType]::Slider)
        $strength.GetCurrentPattern([System.Windows.Automation.RangeValuePattern]::Pattern).SetValue(42)
        $manual = Find-Control $root ([System.Windows.Automation.AutomationElement]::AutomationIdProperty) 'ManualCorrection' ([System.Windows.Automation.ControlType]::RadioButton)
        Select-Control $manual
        $curve = $root.FindFirst(
            [System.Windows.Automation.TreeScope]::Descendants,
            [System.Windows.Automation.PropertyCondition]::new(
                [System.Windows.Automation.AutomationElement]::AutomationIdProperty, 'ManualXPreviewHost'))
        if ($null -eq $curve) { throw 'Manual X curve preview is missing.' }
        $expo = Find-Control $root ([System.Windows.Automation.AutomationElement]::AutomationIdProperty) 'ExpoXSlider' ([System.Windows.Automation.ControlType]::Slider)
        $expo.GetCurrentPattern([System.Windows.Automation.RangeValuePattern]::Pattern).SetValue(37)
        Select-Control $nav
        Select-Control $correctionNav
        $manual = Find-Control $root ([System.Windows.Automation.AutomationElement]::AutomationIdProperty) 'ManualCorrection' ([System.Windows.Automation.ControlType]::RadioButton)
        Assert-Selected $manual 'Manual correction after navigation'
        $expo = Find-Control $root ([System.Windows.Automation.AutomationElement]::AutomationIdProperty) 'ExpoXSlider' ([System.Windows.Automation.ControlType]::Slider)
        if ($expo.GetCurrentPattern([System.Windows.Automation.RangeValuePattern]::Pattern).Current.Value -ne 37) {
            throw 'Correction draft was not retained across navigation.'
        }
    }
    if (Test-Section 'Settings') {
        $settingsNav = Find-Control $root ([System.Windows.Automation.AutomationElement]::AutomationIdProperty) 'SettingsNav' ([System.Windows.Automation.ControlType]::RadioButton)
        Select-Control $settingsNav
        $saveSettings = Find-Control $root ([System.Windows.Automation.AutomationElement]::AutomationIdProperty) 'SaveButton' ([System.Windows.Automation.ControlType]::Button)
        $applySettings = Find-Control $root ([System.Windows.Automation.AutomationElement]::AutomationIdProperty) 'ApplyButton' ([System.Windows.Automation.ControlType]::Button)
        Assert-FocusLayoutStable $saveSettings $applySettings $settingsNav
        Assert-FocusLayoutStable $applySettings $saveSettings $settingsNav
        $timeout = Find-Control $root ([System.Windows.Automation.AutomationElement]::AutomationIdProperty) 'TrackingTimeout' ([System.Windows.Automation.ControlType]::Edit)
        $timeoutValue = $timeout.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern)
        $originalTimeout = $timeoutValue.Current.Value
        $timeoutValue.SetValue('1200')
        if ($applySettings.Current.Name -ne 'Apply settings') { throw 'Settings apply button is not accessible.' }
        Select-Control $nav
        Select-Control $settingsNav
        $timeout = Find-Control $root ([System.Windows.Automation.AutomationElement]::AutomationIdProperty) 'TrackingTimeout' ([System.Windows.Automation.ControlType]::Edit)
        $timeoutValue = $timeout.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern)
        if ($timeoutValue.Current.Value -ne '1200') { throw 'Settings draft was not retained across navigation.' }
        $timeoutValue.SetValue($originalTimeout)
    }
    if (Test-Section 'Visual') {
        $visualNav = Find-Control $root ([System.Windows.Automation.AutomationElement]::AutomationIdProperty) 'VisualNav' ([System.Windows.Automation.ControlType]::RadioButton)
        Select-Control $visualNav
        $saveOverlay = Find-Control $root ([System.Windows.Automation.AutomationElement]::AutomationIdProperty) 'SaveOverlayProfile' ([System.Windows.Automation.ControlType]::Button)
        if (-not $saveOverlay.Current.IsEnabled) { throw 'Visual profile save is unavailable.' }
        foreach ($id in @('OverlayOpacity', 'OverlayBorder', 'OverlayRadius')) {
            $slider = Find-Control $root ([System.Windows.Automation.AutomationElement]::AutomationIdProperty) $id ([System.Windows.Automation.ControlType]::Slider)
            if (-not $slider.Current.IsEnabled) { throw "$id slider is unexpectedly disabled." }
        }
        $overlayEditor = Find-Control $root ([System.Windows.Automation.AutomationElement]::AutomationIdProperty) 'OverlayEditorProfile' ([System.Windows.Automation.ControlType]::ComboBox)
        if (-not $overlayEditor.Current.IsEnabled) { throw 'Overlay profile editor is unavailable.' }
        $visualSelection = $overlayEditor.GetCurrentPattern([System.Windows.Automation.SelectionPattern]::Pattern).Current.GetSelection()
        $visualName = Find-Control $root ([System.Windows.Automation.AutomationElement]::AutomationIdProperty) 'OverlayProfileName' ([System.Windows.Automation.ControlType]::Edit)
        if ($visualSelection.Count -ne 1 -or $visualSelection[0].Current.Name -ne $visualName.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).Current.Value) {
            throw "Selected visual profile name is not displayed correctly: $($visualSelection[0].Current.Name) / $($visualName.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).Current.Value)."
        }
        foreach ($colourButton in @('GradientStart', 'GradientEnd')) {
            $colourDialog = Open-ColourDialog $root $process.Id $colourButton
            $hex = Find-Control $colourDialog ([System.Windows.Automation.AutomationElement]::AutomationIdProperty) 'ColourHex' ([System.Windows.Automation.ControlType]::Edit)
            $hexValue = $hex.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern)
            $originalColour = $hexValue.Current.Value
            $hexValue.SetValue('#ZZZZZZ')
            $confirmColour = Find-Control $colourDialog ([System.Windows.Automation.AutomationElement]::AutomationIdProperty) 'ConfirmColour' ([System.Windows.Automation.ControlType]::Button)
            if ($confirmColour.Current.IsEnabled) { throw 'Invalid hexadecimal colour was accepted.' }
            $hexValue.SetValue('#123456')
            if (-not $confirmColour.Current.IsEnabled) { throw 'Valid hexadecimal colour was rejected.' }
            $cancelColour = Find-Control $colourDialog ([System.Windows.Automation.AutomationElement]::AutomationIdProperty) 'CancelColour' ([System.Windows.Automation.ControlType]::Button)
            $cancelColour.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
            $null = Wait-ColourDialog $process.Id $false
            $colourDialog = Open-ColourDialog $root $process.Id $colourButton
            $hex = Find-Control $colourDialog ([System.Windows.Automation.AutomationElement]::AutomationIdProperty) 'ColourHex' ([System.Windows.Automation.ControlType]::Edit)
            $hexValue = $hex.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern)
            if ($hexValue.Current.Value -ne $originalColour) { throw 'Cancelling changed the colour draft.' }
            $hexValue.SetValue('#123456')
            $confirmColour = Find-Control $colourDialog ([System.Windows.Automation.AutomationElement]::AutomationIdProperty) 'ConfirmColour' ([System.Windows.Automation.ControlType]::Button)
            $confirmColour.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
            $null = Wait-ColourDialog $process.Id $false
            $colourDialog = Open-ColourDialog $root $process.Id $colourButton
            $hex = Find-Control $colourDialog ([System.Windows.Automation.AutomationElement]::AutomationIdProperty) 'ColourHex' ([System.Windows.Automation.ControlType]::Edit)
            $hexValue = $hex.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern)
            if ($hexValue.Current.Value -ne '#123456') { throw 'Confirmed colour was not retained in the draft.' }
            $hexValue.SetValue($originalColour)
            $confirmColour = Find-Control $colourDialog ([System.Windows.Automation.AutomationElement]::AutomationIdProperty) 'ConfirmColour' ([System.Windows.Automation.ControlType]::Button)
            $confirmColour.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
            $null = Wait-ColourDialog $process.Id $false
        }
        $borderSlider = Find-Control $root ([System.Windows.Automation.AutomationElement]::AutomationIdProperty) 'OverlayBorder' ([System.Windows.Automation.ControlType]::Slider)
        $borderValue = $borderSlider.GetCurrentPattern([System.Windows.Automation.RangeValuePattern]::Pattern)
        $originalBorder = $borderValue.Current.Value
        if ($originalBorder -lt $borderValue.Current.Maximum) { $borderValue.SetValue($originalBorder + 1) }
        else { $borderValue.SetValue($originalBorder - 1) }
        $saveOverlay.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
        $saveDialog = Wait-ProfileSaveDialog $process.Id
        $null = Find-Control $saveDialog ([System.Windows.Automation.AutomationElement]::AutomationIdProperty) 'OverwriteProfile' ([System.Windows.Automation.ControlType]::Button)
        $null = Find-Control $saveDialog ([System.Windows.Automation.AutomationElement]::AutomationIdProperty) 'SaveAsNewProfile' ([System.Windows.Automation.ControlType]::Button)
        $cancelSave = Find-Control $saveDialog ([System.Windows.Automation.AutomationElement]::AutomationIdProperty) 'CancelProfileSave' ([System.Windows.Automation.ControlType]::Button)
        $cancelSave.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
        $borderValue.SetValue($originalBorder)
    }

    if (Test-Section 'Game') {
        $gameNav = Find-Control $root ([System.Windows.Automation.AutomationElement]::AutomationIdProperty) 'GameNav' ([System.Windows.Automation.ControlType]::RadioButton)
        Select-Control $gameNav
        $overlayProfiles = Find-Control $root ([System.Windows.Automation.AutomationElement]::AutomationIdProperty) 'ActiveOverlayProfile' ([System.Windows.Automation.ControlType]::ComboBox)
        if (-not $overlayProfiles.Current.IsEnabled) { throw 'Game Bridge overlay profile selection is unavailable.' }
        $profiles = Find-Control $root ([System.Windows.Automation.AutomationElement]::AutomationIdProperty) 'GameProfile' ([System.Windows.Automation.ControlType]::ComboBox)
        # The selected profile is user state (settings.json); the test only reads it.
        $knownProfiles = @('Slay the Spire 2', 'Deep Rock Galactic')
        $expand = $profiles.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern)
        $expand.Expand()
        Start-Sleep -Milliseconds 300
        $profileItems = @($profiles.FindAll([System.Windows.Automation.TreeScope]::Descendants,
            [System.Windows.Automation.PropertyCondition]::new(
                [System.Windows.Automation.AutomationElement]::ControlTypeProperty,
                [System.Windows.Automation.ControlType]::ListItem)) | ForEach-Object { $_.Current.Name })
        $expand.Collapse()
        if (($profileItems -join '|') -ne ($knownProfiles -join '|')) { throw "Game profiles listed: $($profileItems -join ', ')." }
        $selection = $profiles.GetCurrentPattern([System.Windows.Automation.SelectionPattern]::Pattern).Current.GetSelection()
        if ($selection.Count -ne 1 -or $selection[0].Current.Name -notin $knownProfiles) { throw 'No game profile is selected.' }
        $selectedProfile = $selection[0].Current.Name
        $profileDescription = Find-Control $root ([System.Windows.Automation.AutomationElement]::AutomationIdProperty) 'GameProfileMessage' ([System.Windows.Automation.ControlType]::Text)
        if ([string]::IsNullOrWhiteSpace($profileDescription.Current.Name)) { throw 'The selected game profile has no description.' }
        $addProfile = Find-Control $root ([System.Windows.Automation.AutomationElement]::AutomationIdProperty) 'AddGameProfileButton' ([System.Windows.Automation.ControlType]::Button)
        $deleteProfile = Find-Control $root ([System.Windows.Automation.AutomationElement]::AutomationIdProperty) 'DeleteGameProfileButton' ([System.Windows.Automation.ControlType]::Button)
        if ($profiles.Current.BoundingRectangle.Right -gt $addProfile.Current.BoundingRectangle.Left -or
            $addProfile.Current.BoundingRectangle.Right -gt $deleteProfile.Current.BoundingRectangle.Left) {
            throw 'Profile actions are not arranged to the right of the dropdown.'
        }
        foreach ($action in @(@('AddGameProfileButton', 'Adding'), @('DeleteGameProfileButton', 'Deleting'))) {
            $profileButton = Find-Control $root ([System.Windows.Automation.AutomationElement]::AutomationIdProperty) $action[0] ([System.Windows.Automation.ControlType]::Button)
            $profileButton.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
            $profileMessage = Find-Control $root ([System.Windows.Automation.AutomationElement]::AutomationIdProperty) 'GameProfileMessage' ([System.Windows.Automation.ControlType]::Text)
            if ($profileMessage.Current.Name -notlike "$($action[1])*not implemented*") { throw 'Profile preview did not explain that it is unavailable.' }
        }
        $selection = $profiles.GetCurrentPattern([System.Windows.Automation.SelectionPattern]::Pattern).Current.GetSelection()
        if ($selection.Count -ne 1 -or $selection[0].Current.Name -ne $selectedProfile) { throw 'Profile preview changed the selected game.' }
        $diagnostics = Find-Control $root ([System.Windows.Automation.AutomationElement]::AutomationIdProperty) 'DiagnosticsButton' ([System.Windows.Automation.ControlType]::Button)
        if ($diagnostics.Current.Name -ne 'Show element list') { throw 'Game list did not start hidden.' }
        $diagnostics.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
        $list = Find-Control $root ([System.Windows.Automation.AutomationElement]::AutomationIdProperty) 'DiagnosticList' ([System.Windows.Automation.ControlType]::DataGrid)
        if ($diagnostics.Current.Name -ne 'Hide element list') { throw 'Game list toggle did not update.' }
        $diagnostics.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
        if ($diagnostics.Current.Name -ne 'Show element list') { throw 'Game list did not hide.' }
        $clicks = Find-Control $root ([System.Windows.Automation.AutomationElement]::AutomationIdProperty) 'BridgeClickButton' ([System.Windows.Automation.ControlType]::Button)
        if ($clicks.Current.IsEnabled) { throw 'Target clicks must start disabled.' }
    }

    if (-not $process.CloseMainWindow() -or -not $process.WaitForExit(20000)) {
        throw 'WPF window did not close cleanly.'
    }
    if ($process.ExitCode -ne 0) { throw "App exited with code $($process.ExitCode)." }
    Write-Output "PASS: WPF $($Section -join ', '), initialization and shutdown"
}
finally {
    $process.Refresh()
    if (-not $process.HasExited) { Stop-Process -Id $process.Id -Force }
}
