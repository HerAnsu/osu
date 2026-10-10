// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Framework.Bindables;
using osu.Game.Localisation;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.Generators;
using osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard.Generators.Implementations;

namespace osu.Game.Rulesets.Osu.Edit.MappingTools.Tools.GeometryDashboard
{
    public static class GeometryDashboardStrings
    {
        public static readonly Bindable<Language> ActiveLanguage = new Bindable<Language>(Language.ru);

        public static bool IsRussian => ActiveLanguage.Value == Language.ru;

        public static string Get(string ru, string en) => IsRussian ? ru : en;

        // Header & Tabs
        public static string DashboardTitle => Get("Геометрический дашборд", "Geometry Dashboard");
        public static string TabSettings => Get("Параметры", "Settings");
        public static string TabGenerators(int active, int total) =>
            Get($"Генераторы ({active}/{total})", $"Generators ({active}/{total})");
        public static string CloseTooltip => Get("Закрыть (Esc)", "Close (Esc)");

        // Stats bar
        public static string StatPoints(int count) => Get($"{count} точек", $"{count} points");
        public static string StatLines(int count) => Get($"{count} прямых", $"{count} lines");
        public static string StatCircles(int count) => Get($"{count} окр.", $"{count} circles");

        // Settings tab sections
        public static string SectionModes => Get("Режимы работы", "Operating Modes");
        public static string GeometryOverlayCaption => Get("Отображение геометрии", "Geometry Overlay");
        public static string GeometryOverlayHint => Get("Включает отрисовку направляющих линий, окружностей и точек поверх игрового поля.", "Enables rendering of guide lines, circles, and points over the playfield.");

        public static string CursorSnappingCaption => Get("Прилипание курсора", "Cursor Snapping");
        public static string CursorSnappingHint => Get("Притягивает курсор мыши, расстановку новых нот и перемещение объектов к ближайшей геометрии.", "Snaps mouse cursor, note placement, and object movement to nearby geometry.");

        public static string SectionGridSelection => Get("Сетка и выборка объектов", "Grid & Object Selection");
        public static string HitObjectFilterCaption => Get("Фильтр объектов", "Hit-Object Filter");
        public static string HitObjectFilterHint => Get("Определяет, какие ноты участвуют в генерации: выделенные, предыдущие, видимые или все.", "Determines which objects participate in generation: selected, previous, visible, or all.");

        public static string RecentNotesCountCaption => Get("Количество предыдущих нот", "Recent Notes Count");
        public static string RecentNotesCountHint => Get("Число последних нот перед курсором, используемых для автоматического построения геометрии в потоковом маппинге.", "Number of recent notes before cursor used for streaming flow geometry.");

        public static string GeometryLifespanCaption => Get("Время жизни геометрии (мс)", "Geometry Lifespan (ms)");
        public static string GeometryLifespanHint => Get("Время в миллисекундах, в течение которого геометрия плавно угасает и исчезает после прохождения ноты.", "Duration in milliseconds that geometry smoothly fades and disappears after a note has passed.");

        public static string StickySelectionMemory(int count) => Get($"Память выделения: {count} нот", $"Sticky selection: {count} notes");
        public static string ClearStickySelection => Get("Очистить память", "Clear sticky");

        // Freeze & Pin & Smart Retention
        public static string FreezeGeometryButton => Get("Заморозить (Shift+N / L)", "Freeze (Shift+N / L)");
        public static string UnfreezeGeometryButton => Get("Разморозить (Shift+N / L)", "Unfreeze (Shift+N / L)");
        public static string FreezeGeometryTooltip => Get("Заморозить текущие направляющие на экране (Shift+N / L)", "Freeze current guide lines on screen (Shift+N / L)");
        public static string UnfreezeGeometryTooltip => Get("Разморозить / очистить зафиксированные направляющие (Shift+N / L)", "Unfreeze / clear frozen guides (Shift+N / L)");
        public static string FrozenObjectsCount(int count) => Get($"Заморожено: {count}", $"Frozen: {count}");

        public static string PinSelectionButton => Get("Закрепить ноты (P)", "Pin notes (P)");
        public static string UnpinSelectionButton => Get("Открепить (P)", "Unpin (P)");
        public static string PinSelectionTooltip => Get("Зафиксировать текущие ноты как базу для генераторов (P)", "Lock current notes as base generator inputs (P)");
        public static string UnpinSelectionTooltip => Get("Открепить опорные ноты (P)", "Unpin source reference notes (P)");
        public static string SelectionPinnedStatus(int count) => Get($"Опорные ноты закреплены ({count} шт.)", $"Source notes pinned ({count})");

        public static string SmartRetentionCaption => Get("Умное удержание геометрии", "Smart Geometry Retention");
        public static string SmartRetentionHint => Get("Не сбрасывать направляющие предыдущей группы нот при перемещении одиночной ноты.", "Retain guides from previous note group when selecting or moving a single note.");

        public static string ConstructionDepthCaption => Get("Глубина построений (Слои)", "Construction Depth (Layers)");
        public static string ConstructionDepthHint => Get("1 = только точки нот; 2 = прямые и базовые фигуры; 3 = пересечения и паттерны; 4 = глубокая рекурсия.", "1 = note points only; 2 = lines & basic shapes; 3 = intersections & patterns; 4 = deep recursion.");

        public static string SectionPrecision => Get("Точность и дистанции", "Precision & Distances");
        public static string SnapRadiusCaption => Get("Радиус прилипания (пикс.)", "Snap Radius (px)");
        public static string SnapRadiusHint => Get("Дистанция в пикселях игрового поля, в пределах которой курсор притягивается к геометрии.", "Distance in playfield pixels within which cursor snaps to geometry.");

        public static string MergeToleranceCaption => Get("Погрешность объединения (пикс.)", "Merge Tolerance (px)");
        public static string MergeToleranceHint => Get("Расстояние, ближе которого почти совпадающие точки и линии сливаются в одну, устраняя дубликаты.", "Distance below which nearly overlapping points and lines merge into one, eliminating duplicates.");

        // Visual preferences section
        public static string SectionVisualPreferences => Get("Визуальное оформление", "Visual Preferences");
        public static string VirtualPointPreferences => Get("Настройки точек", "Virtual Point Preferences");
        public static string VirtualLinePreferences => Get("Настройки линий", "Virtual Line Preferences");
        public static string VirtualCirclePreferences => Get("Настройки окружностей", "Virtual Circle Preferences");

        public static string PointSizeCaption => Get("Масштаб размера точек", "Point Size Scale");
        public static string PointSizeHint => Get("Множитель размера виртуальных точек на игровом поле.", "Size scale factor for virtual points on the playfield.");
        public static string PointOpacityCaption => Get("Прозрачность точек", "Point Opacity");
        public static string PointOpacityHint => Get("Базовая непрозрачность виртуальных точек.", "Base opacity of virtual points.");

        public static string LineThicknessCaption => Get("Толщина линий", "Line Thickness Scale");
        public static string LineThicknessHint => Get("Множитель толщины виртуальных направляющих линий.", "Thickness scale factor for virtual guide lines.");
        public static string LineOpacityCaption => Get("Прозрачность линий", "Line Opacity");
        public static string LineOpacityHint => Get("Базовая непрозрачность направляющих линий.", "Base opacity of guide lines.");

        public static string CircleThicknessCaption => Get("Толщина окружностей", "Circle Thickness Scale");
        public static string CircleThicknessHint => Get("Множитель толщины обводки виртуальных окружностей.", "Outline thickness scale factor for virtual circles.");
        public static string CircleOpacityCaption => Get("Прозрачность окружностей", "Circle Opacity");
        public static string CircleOpacityHint => Get("Базовая непрозрачность виртуальных окружностей.", "Base opacity of virtual circles.");

        public static string ColorByLayerCaption => Get("Цвет по глубине слоя", "Color by Layer Depth");
        public static string ColorByLayerHint => Get("Окрашивать элементы по слою инцепции вместо уникальных цветов типов генераторов.", "Color elements by inception layer depth instead of unique generator colors.");
        public static string Layer0Label => Get("Слой 0 (ноты)", "Layer 0 (Notes)");
        public static string Layer1Label => Get("Слой 1 (геометрия)", "Layer 1 (Geometry)");
        public static string Layer2PlusLabel => Get("Слой 2+ (паттерны)", "Layer 2+ (Patterns)");
        public static string ColorByLayerLegendNote => Get("Заменяет индивидуальные цвета типов объектов на цветовую шкалу глубины генерации.", "Overrides object type colors with generation depth color scale.");

        public static string SectionHotkeys => Get("Горячие клавиши", "Hotkeys & Shortcuts");
        public static string TipCardHeader => Get("Совет по хоткеям", "Shortcut Tip");
        public static string TipCardBody => Get(
            "Shift+N или L — заморозить/разморозить направляющие на экране. P — закрепить/открепить опорные ноты для генераторов. При перемещении ноты 4 умное удержание автоматически сохраняет окружности от первых 3 нот. Зажмите Alt для временного переключения прилипания.",
            "Shift+N or L — freeze/unfreeze guides on screen. P — pin/unpin reference notes for generators. When moving note 4, smart retention automatically keeps circles from notes 1-3. Hold Alt to temporarily toggle snapping.");

        // Generator settings
        public static string GeneratorSettingsTooltip => Get("Настройки генератора", "Generator Settings");
        public static string GeneratorSettingsCardTitle => Get("Параметры генератора", "Generator Parameters");
        public static string GeneratorSettingActive => Get("Активен", "Active");
        public static string GeneratorSettingSequential => Get("Последовательный режим", "Sequential");
        public static string GeneratorSettingSequentialHint => Get("Брать только последовательные пары/тройки нот вместо всех комбинаций.", "Only process consecutive objects instead of all pairwise combinations.");
        public static string GeneratorSettingDeep => Get("Глубокий поиск", "Deep");
        public static string GeneratorSettingDeepHint => Get("Брать объекты со всех предыдущих слоев, а не только с последнего.", "Use objects from all previous layers, not just the last one.");
        public static string GeneratorSettingDeepForcedHint => Get("Всегда включено: генератор связывает разнородные объекты из разных слоев (точки и линии/окружности).", "Always enabled: generator links heterogeneous objects across layers (points with lines/circles).");
        public static string GeneratorSettingRelevancyRatio => Get("Коэффициент релевантности", "Relevancy Ratio");
        public static string GeneratorSettingRelevancyRatioHint => Get("Множитель релевантности для создаваемых объектов.", "Relevancy multiplier for generated objects.");
        public static string GeneratorSettingGeneratesInheritable => Get("Наследуемые объекты", "Generates Inheritable");
        public static string GeneratorSettingGeneratesInheritableHint => Get("Разрешить последующим генераторам использовать созданные объекты.", "Allow subsequent layers to use created objects as inputs.");
        public static string GeneratorSettingNotApplicable => Get("Не применимо к этому генератору", "Not applicable to this generator");
        public static string GeneratorSettingInputSelection => Get("Фильтр входных объектов", "Input Selection");
        public static string AdvancedSettingsToggle => Get("Расширенные параметры", "Advanced Settings");
        public static string AdvancedSettingsToggleHint => Get("Тонкая настройка релевантности, слоев и источников", "Fine-tune relevancy, layer search, and object sources");

        public static string PredicateNeedSelected => Get("Брать только выделенные пользователем объекты", "Only process currently selected objects");
        public static string PredicateNeedLocked => Get("Брать только закрепленные ноты (P)", "Only process pinned reference objects (P)");
        public static string PredicateNeedGeneratedByThis => Get("Только объекты, созданные этим генератором", "Only objects created by this generator");
        public static string PredicateNeedGeneratedNotByThis => Get("Только объекты, созданные другими генераторами", "Only objects created by other generators");

        public static string PredicateNeedSelectedShort => Get("Выделенные", "Selected");
        public static string PredicateNeedLockedShort => Get("Залоченные", "Locked");
        public static string PredicateNeedGeneratedByThisShort => Get("Этот ген.", "This gen");
        public static string PredicateNeedGeneratedNotByThisShort => Get("Другие", "Other sources");
        public static string FilterInputsTitle => Get("Фильтр входных объектов:", "Input object filters:");
        public static string PredicateSourcesTitle => Get("Источники объектов:", "Object sources:");
        public static string ResetGeneratorTooltip => Get("Сбросить параметры этого генератора к начальным", "Reset this generator's settings to default");
        public static string ButtonResetGenerator => Get("Сбросить параметры", "Reset to default");
        public static string CollapseSettingsTooltip => Get("Свернуть параметры", "Collapse settings");

        public static string BadgeBasic => Get("Базовый", "Base");
        public static string BadgeIntermediate => Get("Геометрия", "Geom");
        public static string BadgeAdvanced => Get("Паттерн", "Pattern");

        // Generator-specific properties
        public static string SettingAngleCaption => Get("Угол поворота (°)", "Rotation Angle (°)");
        public static string SettingScalarCaption => Get("Масштаб", "Scale Factor");
        public static string SettingRadiusCaption => Get("Радиус окружности (пикс.)", "Circle Radius (px)");
        public static string SettingPointDensityCaption => Get("Плотность точек слайдера", "Slider Point Density");

        // Generators tab toolbar
        public static string SearchPlaceholder => Get("Поиск генераторов...", "Search generators...");
        public static string PresetDropdownCaption => Get("Пресет конфигурации", "Configuration Preset");
        public static string PresetDropdownHint => Get("Быстро переключает набор активных генераторов под выбранный стиль маппинга.", "Quickly switches the active generator set for a chosen mapping style.");

        public static string ButtonNewPreset => Get("+ Пресет", "+ Preset");
        public static string ButtonNewPresetTooltip => Get("Сохранить текущую комбинацию генераторов как новый пресет", "Save current generator combination as a new preset");
        public static string ButtonUpdatePreset => Get("Обновить", "Update");
        public static string ButtonUpdatePresetTooltip => Get("Перезаписать выбранный пользовательский пресет текущими настройками", "Overwrite selected custom preset with current settings");
        public static string ButtonDeletePreset => Get("Удалить", "Delete");
        public static string ButtonDeletePresetTooltip => Get("Удалить выбранный пользовательский пресет", "Delete selected custom preset");

        public static string SavePresetCardTitle => Get("Новый пресет конфигурации", "New Configuration Preset");
        public static string SavePresetCardPlaceholder => Get("Введите название пресета...", "Enter preset name...");
        public static string ButtonSave => Get("Сохранить", "Save");
        public static string ButtonCancel => Get("Отмена", "Cancel");

        public static string ButtonEnableAll => Get("Включить всё", "Enable All");
        public static string ButtonDisableAll => Get("Выключить всё", "Disable All");
        public static string ButtonReset => Get("Сброс", "Reset");

        // Category filter pills
        public static string FilterAll(int count) => Get($"Все ({count})", $"All ({count})");
        public static string FilterActive(int count) => Get($"Активные ({count})", $"Active ({count})");
        public static string FilterBasic(int count) => Get($"Базовые ({count})", $"Base ({count})");
        public static string FilterIntermediate(int count) => Get($"Геометрия ({count})", $"Geom ({count})");
        public static string FilterAdvanced(int count) => Get($"Паттерны ({count})", $"Patterns ({count})");

        public static string FilterAllTooltip => Get("Показать все генераторы", "Show all generators");
        public static string FilterActiveTooltip => Get("Показать только включенные генераторы", "Show only active generators");
        public static string FilterBasicTooltip => Get("Показать базовые генераторы (ноты, слайдеры)", "Show base generators (hit objects & sliders)");
        public static string FilterIntermediateTooltip => Get("Показать геометрические построения (линии, дуги, центры)", "Show geometric constructions (lines, circles, bisectors)");
        public static string FilterAdvancedTooltip => Get("Показать генераторы паттернов и фигур (полигоны, симметрия, перенос)", "Show pattern generators (polygons, symmetry, pattern transfer)");

        // Categories
        public static string CategoryBasic => Get("Базовые элементы", "Base Elements (Hit Objects)");
        public static string CategoryIntermediate => Get("Геометрические построения", "Geometric Constructions");
        public static string CategoryAdvanced => Get("Продвинутые паттерны и пересечения", "Advanced Patterns & Intersections");
        public static string CategoryCount(int active, int total) => Get($"{active} из {total}", $"{active} of {total}");
        public static string NotFoundText => Get("Генераторы не найдены", "No generators found");

        // Presets names
        public static string GetPresetName(GeneratorPreset preset) => preset switch
        {
            GeneratorPreset.Default => Get("По умолчанию", "Default"),
            GeneratorPreset.FlowAndJumps => Get("Потоковый маппинг", "Flow & Jumps"),
            GeneratorPreset.BlanketsAndCircles => Get("Одеяла и дуги", "Blankets & Circles"),
            GeneratorPreset.PolygonsAndSymmetry => Get("Симметрия и фигуры", "Symmetry & Polygons"),
            GeneratorPreset.PatternTransforms => Get("Клонирование паттернов", "Pattern Transforms"),
            GeneratorPreset.MinimalLines => Get("Минимальный (только линии)", "Minimal (Lines Only)"),
            _ => preset.ToString()
        };

        // Metadata for all 34 generators
        public static (string title, string description) GetGeneratorTexts(RelevantObjectsGenerator gen) => gen switch
        {
            StartPointGenerator => (
                Get("Точки на нотах и слайдерах", "Hit Object & Slider Start Points"),
                Get("Виртуальные точки в координатах всех кругов и начал слайдеров.", "Virtual points at coordinates of all circles and slider heads.")
            ),
            SliderEndGenerator => (
                Get("Концы слайдеров", "Slider End Points"),
                Get("Виртуальные точки на хвостах слайдеров.", "Virtual points at slider tails.")
            ),
            AnchorPointGenerator => (
                Get("Узлы (анкеры) слайдеров", "Slider Anchor Nodes"),
                Get("Виртуальные точки на промежуточных узлах изгиба кривой.", "Virtual points on intermediate curve control anchors.")
            ),
            LastAnchorGenerator => (
                Get("Предпоследний узел слайдера", "Pre-Tail Slider Anchor"),
                Get("Точка на последнем узле слайдера перед хвостом.", "Point at the last slider anchor before the tail.")
            ),
            LinearLineGenerator => (
                Get("Направляющие прямых слайдеров", "Linear Slider Axis Guides"),
                Get("Бесконечная прямая линия вдоль оси линейного слайдера.", "Infinite straight line along the axis of linear sliders.")
            ),
            SliderPathGenerator => (
                Get("Путь и контур слайдера", "Slider Path & Contour"),
                Get("Аппроксимированная геометрия вдоль всей длины слайдера.", "Sampled geometry along the entire slider curve length.")
            ),
            PerfectCircleGenerator => (
                Get("Окружность круглого слайдера", "Circular Arc Full Circle"),
                Get("Полная окружность, на дуге которой расположен круглый слайдер.", "Full circumference containing the circular slider arc.")
            ),
            PerfectCircleBlanketGenerator => (
                Get("Центр круглого слайдера", "Blanket Center Point"),
                Get("Точка в математическом центре дуги слайдера для создания «одеял».", "Mathematical center of the circular arc for creating blankets.")
            ),
            SliderTailFlowGenerator => (
                Get("Направляющая потока из хвоста", "Slider Tail Flow Guide"),
                Get("Продолжает касательную выхода из хвоста слайдера прямой линией для плавного перехода.", "Projects the exit tangent from the slider tail for seamless flow.")
            ),
            LineGenerator => (
                Get("Прямые между точками", "Lines Between Points"),
                Get("Бесконечная прямая линия через каждые две активные точки.", "Infinite straight line passing through every pair of active points.")
            ),
            IntersectionGenerator => (
                Get("Точки пересечений", "Intersection Points"),
                Get("Точки на всех пересечениях прямых с прямыми и с окружностями.", "Points at intersections between lines and other lines/circles.")
            ),
            PointBisectorGenerator => (
                Get("Серединный перпендикуляр", "Perpendicular Bisector"),
                Get("Прямая через середину отрезка между двумя точками под 90°.", "Line through the midpoint of two points at a 90° angle.")
            ),
            AngleBisectorGenerator => (
                Get("Биссектрисы углов", "Angle Bisectors"),
                Get("Две взаимно перпендикулярные прямые, делящие угол между линиями пополам.", "Two perpendicular lines bisecting the angle between lines.")
            ),
            AveragePointGenerator2 => (
                Get("Середина отрезка (2 точки)", "Midpoint (2 Points)"),
                Get("Виртуальная точка ровно посредине между двумя точками.", "Virtual point exactly midway between two points.")
            ),
            AveragePointGenerator3 => (
                Get("Центроид 3 точек", "Centroid (3 Points)"),
                Get("Центр тяжести треугольника, образованного тремя точками.", "Center of mass of the triangle formed by three points.")
            ),
            PerpendicularGenerator => (
                Get("Перпендикуляр к прямой", "Perpendicular to Line"),
                Get("Прямая линия, опущенная из точки на заданную прямую под 90°.", "Line dropped from a point onto a given line at 90°.")
            ),
            ParallelismGenerator => (
                Get("Параллельная линия через точку", "Parallel Line Through Point"),
                Get("Прямая линия через точку параллельно заданной прямой.", "Straight line through a point parallel to a given line.")
            ),
            EqualSpacingGenerator => (
                Get("Окружность равного расстояния", "Equidistant Circle"),
                Get("Окружность с центром в первой точке и радиусом до второй.", "Circle centered at the first point with radius to the second.")
            ),
            SinglePointCircleGenerator => (
                Get("Окружность фиксированного радиуса", "Fixed Radius Circle"),
                Get("Окружность заданного радиуса с центром в каждой точке.", "Circle with configured fixed radius centered at each point.")
            ),
            CircumcircleGenerator => (
                Get("Описанная окружность (3 точки)", "Circumcircle (3 Points)"),
                Get("Строит идеальную окружность, проходящую точно через любые 3 точки.", "Circumscribed circle passing precisely through three points.")
            ),
            DiameterCircleGenerator => (
                Get("Окружность диаметра (Теорема Фалеса)", "Thales Diameter Circle"),
                Get("Окружность на отрезке из 2 точек как на диаметре (прямой угол 90°).", "Circle with diameter formed by 2 points (Thales 90° theorem).")
            ),
            TriangleGenerator => (
                Get("Правильный треугольник (по часовой)", "Equilateral Triangle (CW)"),
                Get("Достраивает третью вершину равностороннего треугольника по часовой стрелке.", "Constructs third vertex of equilateral triangle clockwise.")
            ),
            TriangleGenerator2 => (
                Get("Центр правильного треугольника", "Equilateral Triangle Center"),
                Get("Находит центр (центроид) равностороннего треугольника на основе двух точек.", "Generates the circumcenters (centroids) of equilateral triangles on each side.")
            ),
            SquareGenerator => (
                Get("Квадрат по стороне (вправо)", "Square from Side (CW)"),
                Get("Достраивает квадрат по стороне из 2 точек по часовой стрелке.", "Constructs a square on 2-point side clockwise.")
            ),
            SquareGenerator2 => (
                Get("Квадрат по стороне (влево)", "Square from Side (CCW)"),
                Get("Достраивает квадрат по стороне из 2 точек против часовой стрелки.", "Constructs a square on 2-point side counter-clockwise.")
            ),
            TangentCircleGenerator => (
                Get("Касательные окружности", "Tangent Circles to Circle"),
                Get("Окружности, касающиеся заданной окружности и проходящие через точки.", "Circles tangent to a given circle and passing through points.")
            ),
            CircleTangentGenerator => (
                Get("Касательные прямые к окружности", "Tangent Lines to Circle"),
                Get("Прямые касательные к окружности, проходящие через внешнюю точку.", "Straight tangent lines to a circle passing through an external point.")
            ),
            SymmetryGenerator => (
                Get("Осевая зеркальная симметрия", "Axial Mirror Symmetry"),
                Get("Зеркально отражает точки и объекты относительно оси симметрии.", "Reflects points and objects across a symmetry axis line.")
            ),
            ScaleRotateGenerator => (
                Get("Поворот и масштабирование", "Rotate & Scale Transform"),
                Get("Поворачивает и масштабирует объекты вокруг опорного центра на угол.", "Rotates and scales objects around an origin center.")
            ),
            SameTransformGenerator2 => (
                Get("Трансформация (2 точки)", "Pattern Transfer (2 Points)"),
                Get("Перенос паттерна между двумя точками с сохранением шага и масштаба.", "Pattern transfer between 2 points preserving step and scale.")
            ),
            SameTransformGenerator3 => (
                Get("Трансформация (3 точки)", "Pattern Transfer (3 Points)"),
                Get("Перенос паттерна по трем опорным точкам с сохранением масштаба и поворота.", "Pattern transfer across 3 reference points preserving rotation and scale.")
            ),
            SameTransformGenerator3Reversed => (
                Get("Обратная трансформация (3 точки)", "Inverse Transfer (3 Points)"),
                Get("Обратный перенос паттерна по 3 точкам.", "Reversed pattern transfer across 3 points.")
            ),
            SameTransformGenerator4 => (
                Get("Трансформация (4 точки)", "Complex Transfer (4 Points)"),
                Get("Сложный перенос пространственного паттерна по 4 опорным точкам.", "Complex spatial pattern transfer across 4 reference points.")
            ),
            _ => (
                gen.Name,
                gen.Tooltip
            )
        };
    }
}
