namespace Mwm.Persistence.PlayerPrefs
{
    internal interface IPlayerPreferences
    {
        bool HasKey(string key);
        string GetString(string key);
        int GetInt(string key, int fallback);
        void SetString(string key, string value);
        void SetInt(string key, int value);
        void DeleteKey(string key);
        void Save();
    }
}
