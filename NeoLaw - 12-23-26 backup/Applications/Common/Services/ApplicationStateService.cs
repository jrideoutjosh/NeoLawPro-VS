using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Threading.Tasks;

namespace Common.Services
{
    /// <summary>
    /// Service for managing application state and preferences
    /// </summary>
    public class ApplicationStateService
    {
        private bool _isInitialized;
        private readonly string _settingsDirectory;
        private readonly string _globalSettingsFilePath;
        private readonly Dictionary<string, object> _globalSettings;
        private readonly Dictionary<int, Dictionary<string, object>> _userPreferences;
        
        /// <summary>
        /// Initializes a new instance of the ApplicationStateService class
        /// </summary>
        public ApplicationStateService()
        {
            _settingsDirectory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MatrX", "Settings");
            _globalSettingsFilePath = Path.Combine(_settingsDirectory, "global_settings.json");
            _globalSettings = new Dictionary<string, object>();
            _userPreferences = new Dictionary<int, Dictionary<string, object>>();
        }
        
        /// <summary>
        /// Initializes the application state service
        /// </summary>
        /// <returns>Task representing the asynchronous operation</returns>
        public async Task InitializeAsync()
        {
            try
            {
                if (_isInitialized)
                    return;
                
                // Ensure settings directory exists
                Directory.CreateDirectory(_settingsDirectory);
                
                // Load global settings
                await LoadGlobalSettingsAsync();
                
                _isInitialized = true;
                
                LogInfo("Application state service initialized");
            }
            catch (Exception ex)
            {
                LogError($"Error initializing application state service: {ex.Message}", ex);
                throw;
            }
        }
        
        /// <summary>
        /// Loads global settings
        /// </summary>
        /// <returns>Task representing the asynchronous operation</returns>
        private async Task LoadGlobalSettingsAsync()
        {
            try
            {
                if (File.Exists(_globalSettingsFilePath))
                {
                    // Read settings file
                    var jsonString = await File.ReadAllTextAsync(_globalSettingsFilePath);
                    
                    // Parse settings
                    var settings = JsonSerializer.Deserialize<Dictionary<string, object>>(jsonString, new JsonSerializerOptions
                    {
                        PropertyNameCaseInsensitive = true
                    });
                    
                    if (settings != null)
                    {
                        _globalSettings.Clear();
                        
                        foreach (var setting in settings)
                        {
                            _globalSettings[setting.Key] = setting.Value;
                        }
                    }
                    
                    LogInfo($"Loaded {_globalSettings.Count} global settings");
                }
                else
                {
                    // Create default settings
                    _globalSettings["EnableAutoUpdates"] = true;
                    _globalSettings["EnableTelemetry"] = true;
                    _globalSettings["EnableNotifications"] = true;
                    _globalSettings["AutoSaveInterval"] = 5; // minutes
                    _globalSettings["Theme"] = "Light";
                    _globalSettings["Language"] = "en-US";
                    
                    // Save default settings
                    await SaveGlobalSettingsAsync();
                    
                    LogInfo("Created default global settings");
                }
            }
            catch (Exception ex)
            {
                LogError($"Error loading global settings: {ex.Message}", ex);
                throw;
            }
        }
        
        /// <summary>
        /// Saves global settings
        /// </summary>
        /// <returns>Task representing the asynchronous operation</returns>
        private async Task SaveGlobalSettingsAsync()
        {
            try
            {
                // Serialize settings
                var jsonString = JsonSerializer.Serialize(_globalSettings, new JsonSerializerOptions
                {
                    WriteIndented = true
                });
                
                // Write settings file
                await File.WriteAllTextAsync(_globalSettingsFilePath, jsonString);
                
                LogInfo("Saved global settings");
            }
            catch (Exception ex)
            {
                LogError($"Error saving global settings: {ex.Message}", ex);
                throw;
            }
        }
        
        /// <summary>
        /// Gets a global setting
        /// </summary>
        /// <typeparam name="T">Setting type</typeparam>
        /// <param name="key">Setting key</param>
        /// <param name="defaultValue">Default value if setting not found</param>
        /// <returns>Setting value</returns>
        public T GetSetting<T>(string key, T defaultValue = default)
        {
            try
            {
                if (string.IsNullOrEmpty(key))
                {
                    return defaultValue;
                }
                
                if (_globalSettings.TryGetValue(key, out var value))
                {
                    if (value is JsonElement jsonElement)
                    {
                        // Handle JsonElement conversion
                        return ConvertJsonElement<T>(jsonElement, defaultValue);
                    }
                    
                    if (value is T typedValue)
                    {
                        return typedValue;
                    }
                    
                    try
                    {
                        // Try to convert to the requested type
                        return (T)Convert.ChangeType(value, typeof(T));
                    }
                    catch
                    {
                        return defaultValue;
                    }
                }
                
                return defaultValue;
            }
            catch (Exception ex)
            {
                LogError($"Error getting setting {key}: {ex.Message}", ex);
                return defaultValue;
            }
        }
        
        /// <summary>
        /// Sets a global setting
        /// </summary>
        /// <typeparam name="T">Setting type</typeparam>
        /// <param name="key">Setting key</param>
        /// <param name="value">Setting value</param>
        /// <returns>Task representing the asynchronous operation</returns>
        public async Task SetSettingAsync<T>(string key, T value)
        {
            try
            {
                if (string.IsNullOrEmpty(key))
                {
                    return;
                }
                
                _globalSettings[key] = value;
                
                // Save settings
                await SaveGlobalSettingsAsync();
                
                LogInfo($"Set global setting {key} to {value}");
            }
            catch (Exception ex)
            {
                LogError($"Error setting setting {key}: {ex.Message}", ex);
                throw;
            }
        }
        
        /// <summary>
        /// Loads user preferences
        /// </summary>
        /// <param name="userId">User ID</param>
        /// <returns>Task representing the asynchronous operation</returns>
        public async Task LoadUserPreferencesAsync(int userId)
        {
            try
            {
                if (userId <= 0)
                {
                    LogWarning("Invalid user ID for loading preferences");
                    return;
                }
                
                // Create user preferences directory if it doesn't exist
                var userPreferencesDirectory = Path.Combine(_settingsDirectory, "Users");
                Directory.CreateDirectory(userPreferencesDirectory);
                
                // User preferences file path
                var userPreferencesFilePath = Path.Combine(userPreferencesDirectory, $"user_{userId}_preferences.json");
                
                if (File.Exists(userPreferencesFilePath))
                {
                    // Read preferences file
                    var jsonString = await File.ReadAllTextAsync(userPreferencesFilePath);
                    
                    // Parse preferences
                    var preferences = JsonSerializer.Deserialize<Dictionary<string, object>>(jsonString, new JsonSerializerOptions
                    {
                        PropertyNameCaseInsensitive = true
                    });
                    
                    if (preferences != null)
                    {
                        if (!_userPreferences.ContainsKey(userId))
                        {
                            _userPreferences[userId] = new Dictionary<string, object>();
                        }
                        else
                        {
                            _userPreferences[userId].Clear();
                        }
                        
                        foreach (var preference in preferences)
                        {
                            _userPreferences[userId][preference.Key] = preference.Value;
                        }
                    }
                    
                    LogInfo($"Loaded {_userPreferences[userId].Count} preferences for user {userId}");
                }
                else
                {
                    // Create default preferences
                    _userPreferences[userId] = new Dictionary<string, object>
                    {
                        ["Theme"] = "System",
                        ["FontSize"] = 12,
                        ["ShowWelcomeScreen"] = true,
                        ["RecentDocuments"] = new List<string>(),
                        ["RecentClients"] = new List<int>(),
                        ["RecentCases"] = new List<int>(),
                        ["DashboardLayout"] = "Default",
                        ["NotificationSettings"] = new Dictionary<string, bool>
                        {
                            ["EnableSoundNotifications"] = true,
                            ["EnableEmailNotifications"] = false,
                            ["EnableSmsNotifications"] = false
                        },
                        ["KeyboardShortcuts"] = new Dictionary<string, string>
                        {
                            ["NewDocument"] = "Ctrl+N",
                            ["Save"] = "Ctrl+S",
                            ["Print"] = "Ctrl+P",
                            ["Find"] = "Ctrl+F"
                        }
                    };
                    
                    // Save default preferences
                    await SaveUserPreferencesAsync(userId);
                    
                    LogInfo($"Created default preferences for user {userId}");
                }
            }
            catch (Exception ex)
            {
                LogError($"Error loading user preferences: {ex.Message}", ex);
                throw;
            }
        }
        
        /// <summary>
        /// Saves user preferences
        /// </summary>
        /// <param name="userId">User ID</param>
        /// <returns>Task representing the asynchronous operation</returns>
        public async Task SaveUserPreferencesAsync(int userId)
        {
            try
            {
                if (userId <= 0)
                {
                    LogWarning("Invalid user ID for saving preferences");
                    return;
                }
                
                if (!_userPreferences.ContainsKey(userId))
                {
                    LogWarning($"No preferences to save for user {userId}");
                    return;
                }
                
                // Create user preferences directory if it doesn't exist
                var userPreferencesDirectory = Path.Combine(_settingsDirectory, "Users");
                Directory.CreateDirectory(userPreferencesDirectory);
                
                // User preferences file path
                var userPreferencesFilePath = Path.Combine(userPreferencesDirectory, $"user_{userId}_preferences.json");
                
                // Serialize preferences
                var jsonString = JsonSerializer.Serialize(_userPreferences[userId], new JsonSerializerOptions
                {
                    WriteIndented = true
                });
                
                // Write preferences file
                await File.WriteAllTextAsync(userPreferencesFilePath, jsonString);
                
                LogInfo($"Saved preferences for user {userId}");
            }
            catch (Exception ex)
            {
                LogError($"Error saving user preferences: {ex.Message}", ex);
                throw;
            }
        }
        
        /// <summary>
        /// Gets a user preference
        /// </summary>
        /// <typeparam name="T">Preference type</typeparam>
        /// <param name="userId">User ID</param>
        /// <param name="key">Preference key</param>
        /// <param name="defaultValue">Default value if preference not found</param>
        /// <returns>Preference value</returns>
        public T GetUserPreference<T>(int userId, string key, T defaultValue = default)
        {
            try
            {
                if (userId <= 0 || string.IsNullOrEmpty(key))
                {
                    return defaultValue;
                }
                
                if (_userPreferences.TryGetValue(userId, out var userPrefs) && userPrefs.TryGetValue(key, out var value))
                {
                    if (value is JsonElement jsonElement)
                    {
                        // Handle JsonElement conversion
                        return ConvertJsonElement<T>(jsonElement, defaultValue);
                    }
                    
                    if (value is T typedValue)
                    {
                        return typedValue;
                    }
                    
                    try
                    {
                        // Try to convert to the requested type
                        return (T)Convert.ChangeType(value, typeof(T));
                    }
                    catch
                    {
                        return defaultValue;
                    }
                }
                
                return defaultValue;
            }
            catch (Exception ex)
            {
                LogError($"Error getting user preference {key} for user {userId}: {ex.Message}", ex);
                return defaultValue;
            }
        }
        
        /// <summary>
        /// Sets a user preference
        /// </summary>
        /// <typeparam name="T">Preference type</typeparam>
        /// <param name="userId">User ID</param>
        /// <param name="key">Preference key</param>
        /// <param name="value">Preference value</param>
        /// <returns>Task representing the asynchronous operation</returns>
        public async Task SetUserPreferenceAsync<T>(int userId, string key, T value)
        {
            try
            {
                if (userId <= 0 || string.IsNullOrEmpty(key))
                {
                    return;
                }
                
                if (!_userPreferences.ContainsKey(userId))
                {
                    _userPreferences[userId] = new Dictionary<string, object>();
                }
                
                _userPreferences[userId][key] = value;
                
                // Save preferences
                await SaveUserPreferencesAsync(userId);
                
                LogInfo($"Set user preference {key} to {value} for user {userId}");
            }
            catch (Exception ex)
            {
                LogError($"Error setting user preference {key} for user {userId}: {ex.Message}", ex);
                throw;
            }
        }
        
        /// <summary>
        /// Converts a JsonElement to the specified type
        /// </summary>
        /// <typeparam name="T">Target type</typeparam>
        /// <param name="element">JsonElement to convert</param>
        /// <param name="defaultValue">Default value if conversion fails</param>
        /// <returns>Converted value</returns>
        private T ConvertJsonElement<T>(JsonElement element, T defaultValue)
        {
            try
            {
                switch (element.ValueKind)
                {
                    case JsonValueKind.String:
                        if (typeof(T) == typeof(string))
                        {
                            return (T)(object)element.GetString();
                        }
                        break;
                        
                    case JsonValueKind.Number:
                        if (typeof(T) == typeof(int))
                        {
                            return (T)(object)element.GetInt32();
                        }
                        if (typeof(T) == typeof(long))
                        {
                            return (T)(object)element.GetInt64();
                        }
                        if (typeof(T) == typeof(double))
                        {
                            return (T)(object)element.GetDouble();
                        }
                        if (typeof(T) == typeof(decimal))
                        {
                            return (T)(object)element.GetDecimal();
                        }
                        break;
                        
                    case JsonValueKind.True:
                    case JsonValueKind.False:
                        if (typeof(T) == typeof(bool))
                        {
                            return (T)(object)element.GetBoolean();
                        }
                        break;
                        
                    case JsonValueKind.Object:
                        return JsonSerializer.Deserialize<T>(element.GetRawText());
                        
                    case JsonValueKind.Array:
                        return JsonSerializer.Deserialize<T>(element.GetRawText());
                }
                
                // If we get here, try to convert using the default JSON deserializer
                return JsonSerializer.Deserialize<T>(element.GetRawText());
            }
            catch
            {
                return defaultValue;
            }
        }
        
        #region Logging Methods
        
        /// <summary>
        /// Logs an informational message
        /// </summary>
        /// <param name="message">Message to log</param>
        private void LogInfo(string message)
        {
            // In a real implementation, this would use a proper logging system
            Debug.WriteLine($"[STATE-INFO] {message}");
        }
        
        /// <summary>
        /// Logs a warning message
        /// </summary>
        /// <param name="message">Message to log</param>
        private void LogWarning(string message)
        {
            // In a real implementation, this would use a proper logging system
            Debug.WriteLine($"[STATE-WARNING] {message}");
        }
        
        /// <summary>
        /// Logs an error message
        /// </summary>
        /// <param name="message">Message to log</param>
        /// <param name="exception">Exception to log</param>
        private void LogError(string message, Exception exception = null)
        {
            // In a real implementation, this would use a proper logging system
            Debug.WriteLine($"[STATE-ERROR] {message}");
            
            if (exception != null)
            {
                Debug.WriteLine($"Exception: {exception}");
            }
        }
        
        #endregion
    }
}