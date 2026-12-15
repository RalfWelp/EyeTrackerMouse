using EyeTrackerMouse;

internal static class NavigationStateTests
{
    public static void Run()
    {
        var navigation = new NavigationState(3);
        int changes = 0;
        navigation.Changed += (_, _) => changes++;
        void Check(bool condition, string message) { if (!condition) throw new Exception(message); }

        Check(navigation.Index == 0, "Navigation must start on the first page");
        Check(!navigation.Select(0) && changes == 0, "Selecting the current page must not raise a change");
        Check(navigation.Select(2) && navigation.Index == 2 && changes == 1, "Selecting another page did not update the state");
        Check(!navigation.Select(-1) && !navigation.Select(3) && navigation.Index == 2 && changes == 1,
            "Out-of-range pages must be ignored");
    }
}
