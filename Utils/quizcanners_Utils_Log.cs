using QuizCanners.Inspect;
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace QuizCanners.Utils
{
    public static class QcLog
    {
        public static bool IfNull<T>(T val, string context) where T : class
        {
            if (val == null)
            {
                Debug.LogError(IsNull(val, context));
                return true;
            }

            return false;
        }

        public static string IsNull<T>(T _, string context) =>
            "{0} ({1}) is not found".F(context, typeof(T).ToPegiStringType());

        public static string CaseNotImplemented(object unimplementedValue)
            => "Case [{0}] ({1}) is not implemented".F(
                unimplementedValue.ToString().SimplifyTypeName(),
                unimplementedValue.GetType().ToPegiStringType());

        public static string CaseNotImplemented<T>(T unimplementedValue, string context)
        {
          //  string valueName;

            var type = typeof(T);


            return "Case [{0}] for [{1}] is not implemented for {2}".F(
               unimplementedValue.ToString().SimplifyTypeName(),
               type.ToPegiStringType(),
               context
               );
        }


        public static InspectableLogging LogHandler = new();

        public class InspectableLogging : IPEGI
        {
            private bool _subscribedToLogs;
            private bool _subscribedToQuit;
            private readonly int _maxLogs;

            public bool SavingLogs
            {
                get => _subscribedToLogs;
                set
                {
                    if (_subscribedToLogs == value)
                        return;

                    _subscribedToLogs = value;

                    if (_subscribedToLogs)
                        Application.logMessageReceived += HandleLog;
                    else
                        Application.logMessageReceived -= HandleLog;

                    if (!_subscribedToQuit) 
                    {
                        _subscribedToQuit = true;
                        Application.quitting += () => SavingLogs = false;
                    }
                }
            }

            private void HandleLog(string logString, string stackTrace, LogType type)
            {
                if (logs.Count > _maxLogs)
                {
                    int toClear = Mathf.FloorToInt(_maxLogs * 0.5f);
                    logs.RemoveRange(toClear, toClear);
                }

                logs.Add(new LogData { Log = logString, Stack = stackTrace, type = type });
            }

            public InspectableLogging (int maxRecods = 300) 
            {
                _maxLogs = maxRecods;
            }

            #region Inspector

            private readonly List<LogData> logs = new();
            private readonly pegi.CollectionInspectorMeta _logMeta = new(labelName: "Logs", showAddButton: false, showEditListButton: false, showCopyPasteOptions: true); // _inspectedLog = -1;
            void IPEGI.Inspect()
            {
                var sub = SavingLogs;
                if ("Save Logs".PL().ToggleIcon(ref sub).NL())
                    SavingLogs = sub;

                if (!_logMeta.IsAnyEntered)
                {
                    if (logs.Count > 10)
                    {
                        if ("Clear All But 5".PL().ClickConfirm(confirmationTag: "Del Logs").NL())
                            logs.RemoveRange(0, logs.Count - 5);
                    }
                    else
                    {
                        if (SavingLogs && "Create Test Logs".PL().Click().NL())
                        {
                            Debug.Log("Debug Log");
                            Debug.LogWarning("Log Warning");
                            Debug.LogError("Log Error");
                            try
                            {
                                int x = 0;
                                int y = 10 / x;
                            }
                            catch (Exception ex)
                            {
                                Debug.LogException(ex);
                            }
                        }
                    }
                }

                if (logs.Count == 0)
                    "NO LOGS YET".NL();
                else
                    _logMeta.Edit_List(logs);
            }

            #endregion
        }

        private class LogData : IPEGI, INeedAttention, ISearchable, IPEGI_ListInspect
        {
            public string Log;
            public string Stack;
            public LogType type;

            public override string ToString() => Log;

            public void InspectInList(ref int edited, int ind)
            {
                if (this.Click_Enter_Attention() | ToString().PL().ClickLabel())
                    edited = ind;
            }

            void IPEGI.Inspect()
            {
                if (type != LogType.Log)
                {
                    Log.PL().WriteWarning();
                    if (!string.IsNullOrEmpty(Stack))
                        Stack.PL().WriteWarning();
                    return;
                }
                "Log:".ConstL().Write_ForCopy(Log, showCopyButton: true).NL();
                "Stack:".PL().Write_ForCopy_Big(Stack, showCopyButton: true).NL();
            }

            public string NeedAttention()
            {
                return type switch
                {
                    LogType.Log or LogType.Warning => null,
                    _ => type.ToString().SimplifyTypeName(),
                };
            }

            public IEnumerator SearchKeywordsEnumerator()
            {
                yield return Log;
                yield return type.ToString();
            }
        }

        public class ChillLogger 
        {
            private bool _logged;
            private readonly bool _logInBuild;
            private double _lastLogged;
            private int _calls;
            private readonly string _name = "error";

            public override string ToString() => _name + (Disabled ? " Disabled" : " Enabled");

            protected bool Disabled => QcDebug.IsRelease && !_logInBuild;
            private static readonly Dictionary<string, int> loggedErrors = new();
            private static readonly Dictionary<string, int> loggedWarnings = new();
            private static readonly object loggedCountsLock = new();

            // Socket and worker threads log through these counters together with the
            // main thread, often all at once when their sockets close. Unsynchronized
            // Dictionary writes can corrupt it and hang a later lookup.
            private static int CountAndIncrement(Dictionary<string, int> counts, string key)
            {
                lock (loggedCountsLock)
                {
                    counts.TryGetValue(key, out int count);
                    counts[key] = count + 1;
                    return count;
                }
            }

            public ChillLogger(string name, bool logInBuild = false)
            {
                _name = name;
#if !UNITY_EDITOR
                _logInBuild = logInBuild;
#else
                _logInBuild = logInBuild;
#endif
            }

            public ChillLogger()
            {

            }

            public void Log_Now(Exception ex, Object obj = null)
            {
                if (Disabled)
                    return;

                if (obj)
                    Debug.LogException(ex, obj);
                else
                    Debug.LogException(ex);

                _lastLogged = QcUnity.TimeSinceStartup();
                _calls = 0;
                _logged = true;
            }

            public void Log_Now(string msg, bool asError, Object obj = null)
            {
                if (Disabled)
                    return;

                if (!_name.IsNullOrEmpty())
                    msg = "{0}: {1}".F(_name, msg); 

                if (_calls > 0)
                    msg += " [+ {0} calls]".F(_calls);

                if (_lastLogged > 0)
                    msg += " [{0} s. later]".F(QcUnity.TimeSinceStartup() - _lastLogged);
                else
                    msg += " [at {0}]".F(QcUnity.TimeSinceStartup());

                if (asError)
                    Debug.LogError(msg, obj);
                else
                    Debug.Log(msg, obj);

                _lastLogged = QcUnity.TimeSinceStartup();
                _calls = 0;
                _logged = true;
            }

            public void Log(string msg = null, float seconds = 5, bool asError = true, Object target = null)
            {
                if (Disabled)
                    return;

                if (!_logged || (QcUnity.TimeSinceStartup() - _lastLogged > seconds))
                    Log_Now(msg, asError, target);
                else
                    _calls++;
            }

            public void Log(Exception err = null, float seconds = 5, Object obj = null)
            {
                if (Disabled)
                    return;

                if (!_logged || (QcUnity.TimeSinceStartup() - _lastLogged > seconds))
                    Log_Now(err, obj);
                else
                    _calls++;
            }

            public void Log_Every(int callCount, string msg = null, bool asError = true, Object obj = null)
            {
                if (Disabled)
                    return;

                if (!_logged || (_calls > callCount))
                    Log_Now(msg, asError, obj);
                else
                    _calls++;
            }

            public static void LogErrorOnce(string msg, string key, Object target = null)
            {
                if (key.IsNullOrEmpty()) 
                {
                    Debug.LogError("Chill Key is Null: " + msg);
                    return;
                }

                int count = CountAndIncrement(loggedErrors, key);

                if (count>0)
                    return;

                if (target)
                    Debug.LogError(msg, target);
                else
                    Debug.LogError(msg);
            }

            public static void LogErrorOnce(Func<string> action, string key, Object target = null)
            {
                if (key.IsNullOrEmpty())
                {
                    Debug.LogError("Chill Key is Null: " + action?.Invoke());
                    return;
                }

                int count = CountAndIncrement(loggedErrors, key);

                if (count > 0)
                    return;

                if (target)
                    Debug.LogError(action(), target);
                else
                    Debug.LogError(action());
            }

            public static void LogWarningOnce(Func<string> action, string key, Object target = null)
            {
                if (key.IsNullOrEmpty())
                {
                    Debug.LogError("Chill Key is Null: " + action());
                    return;
                }

                int count = CountAndIncrement(loggedWarnings, key);

                if (count > 0)
                    return;

                if (target)
                    Debug.LogWarning(action(), target);
                else
                    Debug.LogWarning(action());
            }

            // The text is made from the key, and only for the first call with that key: a caller on a hot path passes a
            // lambda that captures nothing, so a repeated call builds no string and allocates nothing.
            public static void LogWarningOnceForKey(string key, Func<string, string> messageFromKey, Object target = null)
            {
                if (key.IsNullOrEmpty())
                {
                    Debug.LogError("Chill Key is Null: " + messageFromKey(key));
                    return;
                }

                if (CountAndIncrement(loggedWarnings, key) > 0)
                    return;

                if (target)
                    Debug.LogWarning(messageFromKey(key), target);
                else
                    Debug.LogWarning(messageFromKey(key));
            }

            public static void LogWarningOnce(string msg, string key, Object target = null)
            {
                if (key.IsNullOrEmpty())
                {
                    Debug.LogError("Chill Key is Null: " + msg);
                    return;
                }

                int count = CountAndIncrement(loggedWarnings, key);

                if (count > 0)
                    return;

                if (target)
                    Debug.LogWarning(msg, target);
                else
                    Debug.LogWarning(msg);
            }

            public static void LogWarningsExpOnly(Func<string> action, string key, Object target = null)
            {
                if (key.IsNullOrEmpty())
                {
                    Debug.LogError("Chill Key is Null: " + action?.Invoke());
                    return;
                }

                int count = CountAndIncrement(loggedWarnings, key);

                if (count > 4 && !Mathf.IsPowerOfTwo(count))
                    return;

                string logText = (count > 0 ? "{0} times: ".F(count) : "") + action();

                if (target)
                    Debug.LogWarning(logText, target);
                else
                    Debug.LogWarning(logText);
            }

            public static void LogErrosExpOnly(Func<string> action, string key, Object target = null)
            {
                if (key.IsNullOrEmpty())
                {
                    Debug.LogError("Chill Key is Null: " + action?.Invoke());
                    return;
                }

                int count = CountAndIncrement(loggedErrors, key);

                if (count > 4 && !Mathf.IsPowerOfTwo(count))
                    return;

                string logText = (count > 0 ? "{0} times: ".F(count) : "") + action(); 

                if (target)
                    Debug.LogError(logText, target);
                else
                    Debug.LogError(logText);
            }

            // Enum-keyed variants: no key string to build or hash at the call site, counted per enum type and value.
            // Prefer these in loops and per-frame paths; the messages are built only when the log is actually written.
            private static class EnumCounts<T> where T : unmanaged, Enum
            {
                internal static readonly Dictionary<T, int> Errors = new();
                internal static readonly Dictionary<T, int> Warnings = new();
                internal static readonly Dictionary<T, int> Infos = new();
            }

            private static int CountAndIncrement<T>(bool error, T key) where T : unmanaged, Enum
            {
                var counts = error ? EnumCounts<T>.Errors : EnumCounts<T>.Warnings;
                lock (loggedCountsLock)
                {
                    counts.TryGetValue(key, out int count);
                    counts[key] = count + 1;
                    return count;
                }
            }

            private static int CountAndIncrementInfo<T>(T key) where T : unmanaged, Enum
            {
                var counts = EnumCounts<T>.Infos;
                lock (loggedCountsLock)
                {
                    counts.TryGetValue(key, out int count);
                    counts[key] = count + 1;
                    return count;
                }
            }

            private static bool ShouldWriteExp(int count) => count <= 4 || Mathf.IsPowerOfTwo(count);

            public static void LogErrorOnce<T>(T key, Func<string> message, Object target = null) where T : unmanaged, Enum
            {
                if (CountAndIncrement(true, key) > 0) return;
                Debug.LogError(message(), target);
            }

            public static void LogWarningOnce<T>(T key, Func<string> message, Object target = null) where T : unmanaged, Enum
            {
                if (CountAndIncrement(false, key) > 0) return;
                Debug.LogWarning(message(), target);
            }

            public static void LogErrorsExpOnly<T>(T key, Func<string> message, Object target = null) where T : unmanaged, Enum
            {
                int count = CountAndIncrement(true, key);
                if (!ShouldWriteExp(count)) return;
                Debug.LogError((count > 0 ? "{0} times: ".F(count) : "") + message(), target);
            }

            public static void LogWarningsExpOnly<T>(T key, Func<string> message, Object target = null) where T : unmanaged, Enum
            {
                int count = CountAndIncrement(false, key);
                if (!ShouldWriteExp(count)) return;
                Debug.LogWarning((count > 0 ? "{0} times: ".F(count) : "") + message(), target);
            }

            public static void LogInfoExpOnly<T>(T key, Func<string> message, Object target = null) where T : unmanaged, Enum
            {
                int count = CountAndIncrementInfo(key);
                if (!ShouldWriteExp(count)) return;
                Debug.Log((count > 0 ? "{0} times: ".F(count) : "") + message(), target);
            }

            public static void LogExceptionExpOnly<T>(Exception ex, T key, Object target = null) where T : unmanaged, Enum
            {
                if (!ShouldWriteExp(CountAndIncrement(true, key))) return;
                Debug.LogException(ex, target);
            }

            public static void LogExceptionExpOnly(Exception ex, string key, Object target = null)
            {
                if (key.IsNullOrEmpty())
                {
                    Debug.LogException(ex);
                    return;
                }

                int count = CountAndIncrement(loggedErrors, key);

                if (count > 4 && !Mathf.IsPowerOfTwo(count))
                    return;

 
                if (target)
                    Debug.LogException(ex, target);
                else
                    Debug.LogException(ex);
            }
        }
    }
}
