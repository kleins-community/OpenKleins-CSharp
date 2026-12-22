namespace OpenKleins.Patcher.Modules
{
    /// <summary>
    /// Android 平台兼容层，负责登录资料引导
    /// </summary>
    internal static class AndroidPlatformEnvironment
    {
        private const string AndroidLoginAccount = "13800138000";
        private const string AndroidLoginPassword = "openkleins";

        private static IPatcherLog? log;
        private static bool loginProfileChecked;

        internal static void Initialize(IPatcherLog logger)
        {
            log = logger;
        }

        internal static void EnsureLoginProfile()
        {
            if (Application.platform != RuntimePlatform.Android || loginProfileChecked)
            {
                return;
            }

            try
            {
                var account = ILocalStorageSaveManager.GetString("AccountID", "");
                var password = ILocalStorageSaveManager.GetString("Password", "");
                if (!string.IsNullOrEmpty(account) && !string.IsNullOrEmpty(password))
                {
                    loginProfileChecked = true;
                    return;
                }

                ILocalStorageSaveManager.SetString("AccountID", AndroidLoginAccount);
                ILocalStorageSaveManager.SetString("Password", AndroidLoginPassword);
                ILocalStorageSaveManager.SetString("TextToggle", "true");
                ILocalStorageSaveManager.SetString("IsCodeLogin", "false");
                DataCenter.SaveUserProfile();
                loginProfileChecked = true;
                log?.Info("[AndroidEnv] seeded saved Android login profile.");
            }
            catch (Exception ex)
            {
                log?.Warn($"[AndroidEnv] seed Android login profile failed: {LogFields.Err(ex)}.");
            }
        }
    }
}
