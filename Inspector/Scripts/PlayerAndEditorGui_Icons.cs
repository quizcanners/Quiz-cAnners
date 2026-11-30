using System;
using System.Collections.Generic;
using System.IO;
using QuizCanners.Utils;
using Unity.Profiling;
using UnityEngine;
using static QuizCanners.Inspect.LazyLocalization;

namespace QuizCanners.Inspect
{
    public enum Icon
    {
        NO_ICON = 0,
        Alpha, Active, Add, Animation, Audio,
        Back,
        Close, Condition, Config, Copy, Cut, Create, Clear,
        Delete, Done, Download, Down, DownLast, Debug, Dice, Drone,
        Edit, Enter, Exit, Empty, ExitToList, EditList,
        False, FoldedOut, Folder, Folder_Edit,
        Next,
        On, Off,
        Lock, Unlock, List, Link, UnLinked,
        Record, Replace, Refresh,
        Search, Script, Save, SaveAsNew, StateMachine, State, Show, Share, Size, ScreenGrab, Subtract, Swap,
        Stop, SendMessage,
        Selected, UnSelected,
        Question,
        Painter, Pencil, Erase,
        Undo, Redo, UndoDisabled, RedoDisabled,
        Play,
        True, Timeline, Tools,
        Load, Upload,
        Pause, Ping, Pinned, UnPinned,
        Move,
        Red, Green, Blue,
        InActive, Insert,
        Hint, Home, Hide,
        Favorite, UnFavorited,
        Paste,
        Up, UpLast, User,
        Warning, Wait,
        TickBox_Done, TickBox

    }

    public static class Icons_MGMT 
    {
        private const string FOLDER_NAME = "Inspector Icons";

        private static readonly Dictionary<int, Sprite> _managementIcons = new();
        private static readonly ProfilerMarker IconRequestMarker = new("Settings.IMGUI.Icon.Request");
        private static readonly ProfilerMarker IconPollMarker = new("Settings.IMGUI.Icon.Poll");
        private static readonly ProfilerMarker IconAdoptMarker = new("Settings.IMGUI.Icon.Adopt");

        public static bool IsPreloadReady(ResourceRequest request)
        {
            using var poll = IconPollMarker.Auto();
            return request != null && request.isDone;
        }

        // The caller retains one request and polls it for the same icon until complete.
        // Visible controls can still use GetIcon immediately while a preload is pending.
        public static bool TryPreload(this Icon icon, ref ResourceRequest request_Optional)
        {
            if (icon == Icon.Back) icon = Icon.Exit;

            int index = (int)icon;
            if (request_Optional != null && !IsPreloadReady(request_Optional))
                return false;

            if (_managementIcons.ContainsKey(index))
            {
                request_Optional = null;
                return true;
            }

            if (request_Optional == null)
            {
                using var request = IconRequestMarker.Auto();
                request_Optional = Resources.LoadAsync<Sprite>(FOLDER_NAME + "/" + icon);
                return false;
            }

            using var adopt = IconAdoptMarker.Auto();
            Sprite sprite = request_Optional.asset as Sprite;
            if (!sprite)
                Debug.LogError("Failed to load " + icon);

            _managementIcons[index] = sprite;
            request_Optional = null;
            return true;
        }

        internal static bool TryGetTexture(this Icon icon, out Sprite tex)
        {
            tex = icon.GetIcon();
            return tex && tex != null; // Texture2D.whiteTexture;
        }

        public static Sprite GetIcon(this Icon icon)
        {
            if (icon == Icon.Back) icon = Icon.Exit;

            var ind = (int) icon;

            if (_managementIcons.TryGetValue(ind, out var ico))
                return ico;

            switch (icon) {
                case Icon.Red: return ColorIcon(0);
                case Icon.Green: return ColorIcon(1);
                case Icon.Blue: return ColorIcon(2);
                case Icon.Alpha: return ColorIcon(3);
                default:
                    var name = Enum.GetName(typeof(Icon), ind);

                    Sprite tmp = null;
                    
                    if (name != null)
                        tmp = Resources.Load<Sprite>(Path.Combine(FOLDER_NAME, name));

                    if (!tmp)
                        Debug.LogError("Failed to load " + name);

                    _managementIcons[ind] = tmp ? tmp : null; // Texture2D.whiteTexture;

                    return tmp;
            }
        }

        private static List<Sprite> _painterIcons;

        private static Sprite ColorIcon(int ind)
        {
            _painterIcons ??= new List<Sprite>();

            while (_painterIcons.Count <= ind) 
                _painterIcons.Add(null);

            if (_painterIcons[ind] != null) 
                return (_painterIcons[ind]);

            _painterIcons[ind] = Resources.Load<Sprite>(Path.Combine(FOLDER_NAME, TryGetName()));

            string TryGetName() 
            {
                return ind switch
                {
                    0 => "Red",
                    1 => "Green",
                    2 => "Blue",
                    3 => "Alpha",
                    _ => "Alpha",
                };
            }

            return (_painterIcons[ind]);
        }

        public static Sprite GetIcon(this ColorChanel icon) => ColorIcon((int) icon);

        public static Sprite GetIcon(this ColorMask icon) => icon.ToColorChannel().GetIcon();
        
 
    }
    
    internal static class LazyLocalizationForIcons {

        private static readonly TranslationsEnum iconTranslations = new();

        public static LazyTranslation GetTranslations(this Icon msg, int lang = -1)
        {

            if (lang < 0)
                lang = (int)Language;

            int index = (int)msg;

            if (iconTranslations.Initialized(index))
                return iconTranslations.GetWhenInited(index, lang);

            switch (msg) {

                case Icon.Add:          msg.Translate("Add"); break;
                case Icon.Enter:        msg.Translate("Enter", "Click to enter"); break;
                case Icon.Exit:         msg.Translate("Exit", "Click to exit"); break;
                case Icon.Empty:        msg.Translate("Empty"); break;
                case Icon.Selected:    msg.Translate("Select All"); break;
                case Icon.UnSelected:  msg.Translate("Deselect All"); break;
                case Icon.Search:       msg.Translate("Serch"); break;
                case Icon.Show:         msg.Translate("Show"); break;
                case Icon.Hide:         msg.Translate("Hide"); break;
                case Icon.Question:     msg.Translate("Question", "What is this?"); break;
                default:                msg.Translate(msg.ToString().SimplifyTypeName()); break;
            }

            string ukrainian = msg switch
            {
                Icon.NO_ICON => "Без значка",
                Icon.Alpha => "Прозорість",
                Icon.Active => "Активно",
                Icon.Add => "Додати",
                Icon.Animation => "Анімація",
                Icon.Audio => "Звук",
                Icon.Back => "Назад",
                Icon.Close => "Закрити",
                Icon.Condition => "Умова",
                Icon.Config => "Налаштування",
                Icon.Copy => "Копіювати",
                Icon.Cut => "Вирізати",
                Icon.Create => "Створити",
                Icon.Clear => "Очистити",
                Icon.Delete => "Видалити",
                Icon.Done => "Готово",
                Icon.Download => "Завантажити",
                Icon.Down => "Вниз",
                Icon.DownLast => "У кінець",
                Icon.Debug => "Налагодження",
                Icon.Dice => "Випадково",
                Icon.Drone => "Дрон",
                Icon.Edit => "Редагувати",
                Icon.Enter => "Відкрити",
                Icon.Exit => "Назад",
                Icon.Empty => "Порожньо",
                Icon.ExitToList => "До списку",
                Icon.EditList => "Редагувати список",
                Icon.False => "Ні",
                Icon.FoldedOut => "Згорнути",
                Icon.Folder => "Папка",
                Icon.Folder_Edit => "Змінити папку",
                Icon.Next => "Далі",
                Icon.On => "Увімкнено",
                Icon.Off => "Вимкнено",
                Icon.Lock => "Заблокувати",
                Icon.Unlock => "Розблокувати",
                Icon.List => "Список",
                Icon.Link => "З’єднати",
                Icon.UnLinked => "Не з’єднано",
                Icon.Record => "Запис",
                Icon.Replace => "Замінити",
                Icon.Refresh => "Оновити",
                Icon.Search => "Пошук",
                Icon.Script => "Скрипт",
                Icon.Save => "Зберегти",
                Icon.SaveAsNew => "Зберегти як новий",
                Icon.StateMachine => "Стани",
                Icon.State => "Стан",
                Icon.Show => "Показати",
                Icon.Share => "Поділитися",
                Icon.Size => "Розмір",
                Icon.ScreenGrab => "Знімок екрана",
                Icon.Subtract => "Відняти",
                Icon.Swap => "Поміняти місцями",
                Icon.Stop => "Зупинити",
                Icon.SendMessage => "Надіслати повідомлення",
                Icon.Selected => "Вибрати все",
                Icon.UnSelected => "Зняти вибір",
                Icon.Question => "Довідка",
                Icon.Painter => "Малювання",
                Icon.Pencil => "Олівець",
                Icon.Erase => "Стерти",
                Icon.Undo => "Скасувати",
                Icon.Redo => "Повторити",
                Icon.UndoDisabled => "Скасування недоступне",
                Icon.RedoDisabled => "Повторення недоступне",
                Icon.Play => "Відтворити",
                Icon.True => "Так",
                Icon.Timeline => "Шкала часу",
                Icon.Tools => "Інструменти",
                Icon.Load => "Завантажити",
                Icon.Upload => "Вивантажити",
                Icon.Pause => "Призупинити",
                Icon.Ping => "Сигнальна мітка",
                Icon.Pinned => "Закріплено",
                Icon.UnPinned => "Не закріплено",
                Icon.Move => "Перемістити",
                Icon.Red => "Червоний",
                Icon.Green => "Зелений",
                Icon.Blue => "Синій",
                Icon.InActive => "Неактивно",
                Icon.Insert => "Вставити",
                Icon.Hint => "Підказка",
                Icon.Home => "Додому",
                Icon.Hide => "Приховати",
                Icon.Favorite => "В обраному",
                Icon.UnFavorited => "Не в обраному",
                Icon.Paste => "Вставити",
                Icon.Up => "Вгору",
                Icon.UpLast => "На початок",
                Icon.User => "Користувач",
                Icon.Warning => "Попередження",
                Icon.Wait => "Очікування",
                Icon.TickBox_Done => "Позначено",
                Icon.TickBox => "Не позначено",
                _ => null,
            };
            if (ukrainian != null)
                iconTranslations[index].From((int)SystemLanguage.Ukrainian, ukrainian, ukrainian);

            return iconTranslations.GetWhenInited(index, lang);
        }

        public static pegi.TextLabel GetText(this Icon msg, string toolTip, int width)
        {
            var lt = msg.GetText(toolTip);
            lt.width = width;
            return lt;
        }

        public static pegi.TextLabel GetText(this Icon msg, string toolTip = null)
        {
            var lt = msg.GetTranslations();
            var lbl = new pegi.TextLabel(lt != null ? lt.ToString() : msg.ToString());
            if (toolTip != null)
                lbl.toolTip = toolTip;
            return lbl;
        }

        public static string GetDescription(this Icon msg)
        {
            var lt = msg.GetTranslations();
            return lt != null ? lt.details : msg.ToString();
        }

        private static Dictionary<int, LazyTranslation> Translate(this Icon smg, string english)
        {
            var org = iconTranslations[(int)smg];
            org[eng] = new LazyTranslation(english);
            return org;
        }

        private static Dictionary<int, LazyTranslation> Translate(this Icon smg, string english, string englishDetails)
        {
            var org = iconTranslations[(int)smg];
            org[eng] = new LazyTranslation(english, englishDetails);
            return org;
        }
        
        public static string F(this Icon msg, pegi.Msg other) =>  "{0} {1}".F(msg.GetText(), other.GetText());

        public static string F(this pegi.Msg msg, Icon other) => "{0} {1}".F(msg.GetText(), other.GetText());
     
    }


}
