using Android.Content;
using Android.Preferences;
using System;
using System.Diagnostics;

namespace OnlineTelevizor.Platforms.Android
{
    public abstract class CustomSharedPreferencesObject
    {
        private readonly ISharedPreferences _sharedPrefs;
        private readonly ISharedPreferencesEditor _prefsEditor;

        public CustomSharedPreferencesObject()
        {
            var context = global::Android.App.Application.Context;
#pragma warning disable CA1422
            _sharedPrefs = PreferenceManager.GetDefaultSharedPreferences(context);
#pragma warning restore CA1422
            _prefsEditor = _sharedPrefs.Edit();
        }

        protected void SavePersistingSettingValue<T>(string key, T value)
        {
            try
            {
                if (typeof(T) == typeof(string))
                {
                    _prefsEditor.PutString(key, value?.ToString());
                }
                else if (typeof(T) == typeof(bool))
                {
                    _prefsEditor.PutBoolean(key, Convert.ToBoolean(value));
                }
                else if (typeof(T) == typeof(int))
                {
                    _prefsEditor.PutInt(key, Convert.ToInt32(value));
                }
                else if (typeof(T) == typeof(global::Android.Net.Uri))
                {
                    _prefsEditor.PutString(key, value?.ToString());
                }

                _prefsEditor.Commit();
            }
            catch (Exception ex)
            {
                Debug.WriteLine(ex);
            }
        }

        protected bool HasPersistingSettingValue(string key)
        {
            return _sharedPrefs.Contains(key);
        }

        protected T GetPersistingSettingValue<T>(string key)
        {
            T result = default;

            try
            {
                object val;

                if (typeof(T) == typeof(string))
                {
                    val = _sharedPrefs.GetString(key, default);
                }
                else if (typeof(T) == typeof(bool))
                {
                    val = _sharedPrefs.GetBoolean(key, default);
                }
                else if (typeof(T) == typeof(int))
                {
                    val = _sharedPrefs.GetInt(key, default);
                }
                else
                {
                    val = default(T);
                }

                if (val != null)
                {
                    result = (T)Convert.ChangeType(val, typeof(T));
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine(ex);
            }

            return result;
        }
    }
}
