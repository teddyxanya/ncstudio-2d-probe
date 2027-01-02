# Changelog

## v7.9.0 — 2027-01-02
- **Пятнадцатая волна (безопасность IPC-моста `SendPipeCmd`, быстрый возврат `Peck Drill`, защита дуг):**
  - `src/ProbeGenerator.cs` (`SendPipeCmd`): критическая защита от **повторной отправки неидемпотентных команд** (`RUN`, `LOAD`, `SETWORK`, `PAUSE`, `RESUME`, `SIMPULSE`) при сбое `ReadFile` после успешного `WriteFile` — раньше клиент до 6 раз переотправлял команду в `NcCore.dll`, что могло вызвать двойной пуск или повторный сдвиг G54. Добавлена проверка лимита буфера `524200` байт (под 512 КБ буфер `NcProbeBridge.cpp`).
  - `src/PartProject.cs` (`GenerateHoles`, `Peck Drill`): добавлен ускоренный подвод `G00` до `zTop - curD + 0.5` перед следующим рабочим врезанием (экономит время цикла на глубоком сверлении, без зарезов в `StockSimulator`).
  - `src/PartProject.cs` (`TryComputeOffsetContourPath`): в быстром пути для 2-вершинной окружности добавлена проверка совпадения знаков `Bulge` (`v0.Bulge * v1.Bulge > 0`), исключающая ложное распознавание вырожденного контура `+1 / -1`.
  - `src/StockSimulator.cs`: исправлены ложные срабатывания `RAPID_GOUGE` на вертикальном быстром подъёме `G00` со дна уже вырезанного отверстия (особенно на `Peck Drill` со сверлом 118°).
  - `src/SelfTestSuite.cs`: добавлен `TestV790HardcoreAudit`.

## v7.8.0 — 2027-01-02
- **Четырнадцатая волна (`CreateRestMachiningOp`, калибровка шарика X/Y, GDI):**
  - `src/PartProject.cs` (`CreateRestMachiningOp`): при создании операции доработки углов явно сбрасываются конфликтующие флаги `PocketStrategy = 0`, `ContourPocketFill = false`, `VCarveEnabled = false`.
  - `src/ProbeGenerator.cs` (`ComputeCalibratedBallD`): исправлен расчёт при заданном только `measuredY` (когда `measuredX <= 0.05` — раньше усреднялось с нулём и давало `11.95 мм` вместо `1.9 мм`).
  - `src/ProbeGenerator.cs` (`BtnCalib_Click`): исходный диаметр `origBallD` фиксируется до обработчика `bApply.Click`, чтобы повторное нажатие «Рассчитать и применить Ø» в том же окне не применяло поправку дважды; 3 `Font` обёрнуты в `using` (устранены 4 утечки GDI).
  - `src/SelfTestSuite.cs`: добавлен `TestV780FinalAudit`.

## v7.7.0 — 2027-01-02
- **Тринадцатая волна (фаски `ChamferTooLarge`, `PreFlightChecker` и `SafeZ` в пазах):**
  - `src/PartProject.cs` (`GenerateChamfer`): убран сброс `ctx.ChamferTooLarge = false;` в ветке `else` (теперь вторая валидная фаска в проекте не затирает ошибку от первой; `ctx.ChamferCalcText` также не перезаписывается).
  - `src/PartProject.cs` (`GenerateChamfer`, `geom == 7` и `geom == 8`): добавлен явный подъём `EmitRapidZ(ctx, safeZ)` перед ускоренным переездом к пазу/бобышке.
  - `src/PreFlightChecker.cs`: добавлена пооперационная проверка `CHAMFER_TOO_LARGE` с точным `OpId` (работает даже без `genRes`, без дублирования при передаче `genRes`).
  - `src/SelfTestSuite.cs`: добавлен `TestV770ChamferAudit`.

## v7.6.0 — 2027-01-02
- **Двенадцатая волна (точность `EmitRoundedRectPass`, `ClimbCut` и `FinishAllowance` в карманах/пазах):**
  - `src/PartProject.cs` (`GenerateRectPocket`): в чистовом проходе трохоидального кармана точка старта перенесена в `(cx, fy0)` (точно под ожидание `EmitRoundedRectPass`), а для прямоугольных углов (`rFinPath <= 0.05`) добавлено соблюдение направления `ClimbCut`.
  - `src/PartProject.cs` (`GenerateRectPocket`): в обычном кармане со скруглением углов точка старта каждого кольца перенесена с `(lx0 + rRing, ly0)` на `(cx, ly0)` (убрана дублирующая ветка `if (r == 1)`).
  - `src/PartProject.cs` (`GenerateSlot`): захардкоженный чистовой припуск `0.15 мм` заменён на пользовательский `op.FinishAllowance` (`Math.Min(Math.Max(0.01, op.FinishAllowance), rMax * 0.25)`).
  - `src/SelfTestSuite.cs`: добавлен `TestV760PocketSlotAudit`.

## v7.5.0 — 2027-01-02
- **Одиннадцатая волна (геометрия спирального и рампового врезания в `GenerateBoss`):**
  - `src/PartProject.cs` (`GenerateBoss`): исправлено направление смещения спирали врезания (`EntryZ == 2`) для всех 3 форм бобышек (`BossShape == 0` прямоугольник, `1` круг, `2` овал/паз под любым углом `SlotAngleDeg` и при любом `ClimbCut`). Ранее спираль могла строиться внутрь бобышки и зарезать её (особенно на узких/повёрнутых овалах и однопроходных бобышках); теперь спираль всегда строится строго **снаружи** кольца по внешней нормали.
  - `src/PartProject.cs` (`GenerateBoss`, `BossShape == 0`): длина рампы (`EntryZ == 1`) ограничена половиной прямой нижней грани `(x1 - x0) * 0.5 - rCorner`, чтобы на скруглённых бобышках рампа не срезала радиус угла.
  - `src/SelfTestSuite.cs`: добавлен `TestV750BossAudit` (геометрическая проверка отсутствия зареза бобышки на спирали врезания для всех 3 форм и `ArcMismatchCount == 0`).

## v7.4.0 — 2027-01-02
- **Десятая волна (`TextEngrave`, `SurfaceAutoLeveler`, `DxfExporter`):**
  - `src/PartProject.cs` (`GenerateTextEngrave`): санитизация `(`, `)`, `\r`, `\n` в комментарии `' TEXT ENGRAVE "..."` (строгая совместимость с NcStudio 5.5.60); для V-Carve на промежуточных проходах по Z расчёт длины рампы `rampL` переведён на текущую глубину слоя `curDepth = dz * p` вместо полной `depth`.
  - `src/SurfaceAutoLeveler.cs` (`ApplyZMapToGCode`): исправлен баг смещения индексов при ведущих пробелах на строках `G02/G03` (резка идёт по `trim`, а не `rawLine`); добавлена коррекция Z на плоских дугах `G02/G03` без явного слова `Z` (при `curZ < refZ + 0.5`).
  - `src/DxfExporter.cs` (`BuildDxf`): центр окружности цилиндрической заготовки `STOCK` теперь вычисляется через `(wcx, wcy)` (единый источник правды с `GetLocalStockBounds`).
  - `src/SelfTestSuite.cs`: добавлен `TestV740Audit` (`TextEngrave` со скобками, `SurfaceAutoLeveler` с ведущими пробелами и плоской дугой `G03`, `DxfExporter` центр цилиндра `STOCK`).

## v7.3.0 — 2027-01-02
- **Девятая волна (выворот DXF-карманов, наружное резьбофрезерование, GDI-шрифты):**
  - `src/PartProject.cs` (`GenerateContour`): в `ContourPocketFill` добавлена проверка сохранения знака ориентированной площади (`a2 * origArea2 <= 0`) и строгого убывания площади колец — исключён выворот контура наизнанку на узких карманах.
  - `src/PartProject.cs` (`GenerateHoles`): исправлено наружное резьбофрезерование (`!op.ThreadInternal`) — вместо опасного опускания в центр бобышки добавлены опускание, касательная дуга подвода, касательная дуга отвода и подъём строго снаружи бобышки.
  - `src/SpeedsFeedsCalculator.cs`, `src/FastenerHoleDialog.cs`, `src/ToolLibrary.cs`: устранены утечки GDI-шрифтов (`Font` обёрнуты в `using` в диалогах и переиспользуются с `Dispose` в `ToolLibraryDialog`).
  - `src/SelfTestSuite.cs`: добавлен `TestV730DeepAudit` (узкий `ContourPocketFill` и наружная резьба RH/LH с проверкой `ArcMismatchCount == 0` и зазора от центра бобышки).

## v7.2.0 — 2027-01-02
- **Восьмая волна (усиление 3D-симуляции, безопасности, сериализации и GDI):**
  - `src/StockSimulator.cs`: добавлена точная маска цилиндрической заготовки (`wp.Shape == 1`) — исключены ложные `RAPID_GOUGE` на переездах в углах вне радиуса цилиндра и искажение объёма/нормалей на кромке; добавлен конический профиль V-гравера (`op.VCarveEnabled` с `VCarveAngleDeg`); обёрнуты `Font` в `using` в `ShowSimulationDialog` (устранена утечка GDI).
  - `src/PreFlightChecker.cs`: правило `DRILL_ON_MILL` расширено на резьбофрезерование (`HoleMode == 2`); проверка `RAPID_GOUGE` теперь использует `LocalPreviewSegs` и повышенный лимит до `25000` сегментов; обёрнуты `Font` в `using` в `ShowPreFlightDialog`.
  - `src/ProjectSerializer.cs`: добавлен безопасный clamping всех критичных числовых параметров `[Workpiece]` и `[Op_i]` при загрузке `.ncproj` (защита от отрицательных/нулевых/запредельных значений в битых файлах).
  - `src/MillForm.cs`: в `CollectSettingsDict`/`ApplySettingsDict` добавлено сохранение/восстановление 7 настроек v7.x (`mill_dwell_ms`, `mill_vcarve_angle`, `mill_thread_rh`, `mill_adaptive_pocket`, `mill_contour_pocket_fill`, `mill_contour_vcarve`, `mill_text_vcarve`).
  - `src/SelfTestSuite.cs`: добавлен `TestV720Hardening` (цилиндр в `StockSimulator`, конус V-Carve, `DRILL_ON_MILL` для резьбофрезы, clamping в `ProjectSerializer`).

## v7.1.0 — 2027-01-01
- **Полировка UI и отчётов v7.0:**
  - `src/MillForm.cs`: в расширенную панель `pnlAdvanced` добавлены поля `tbDwellMs` (выдержка дна `G04 P<мс>`, 0–60000 мс), `tbVCarveAngle` (угол V-гравера, 15°–150°) и чекбокс `chkThreadRightHand` (правая RH / левая LH резьба) с полной привязкой к `LoadOperation` / `SyncControlsToModel` и подсказками.
  - `src/UnifiedWorkspaceForm.cs`: `chkAutoLevel` («Авто-Z») вынесен в поле класса и синхронизируется внутри `SyncWorkpieceToUi()` (исправляет рассинхрон состояния чекбокса при загрузке `.ncproj` и Undo/Redo); добавлена защита `suppressWpSync`.
  - `src/SetupSheetExporter.cs`: в текстовый и HTML листы наладки добавлены статус `Авто-уровень Z`, бейджи стратегий операций (`[Трохоида]`, `[Резьба P... RH/LH]`, `[G04 ...мс]`, `[V-Carve ...°]`, `[DXF-карман]`) и сводка 3D-симуляции `StockSimulator` (снятый объём, макс. глубина, зарезы `G00`).
  - `src/SelfTestSuite.cs`: добавлен набор проверок `TestV710Polish`.
  - `README.md`: актуализирована версия (`v7.1.0`) и список возможностей v7.x.

## v7.0.6 — 2027-01-01
- **Шестая волна аудита (Сторона B в 3D/DXF, взаимоисключение режимов и резьбофреза для сеток):**
  - `src/SolidModelRenderer.cs` и `src/DxfExporter.cs`: при `ActiveSetupSide == 1` операции `SetupSide == 1` теперь зеркалируются через `PartProject.MirrorOperationGeometryInPlace` (3D-модель и DXF Стороны B полностью совпадают с G-кодом).
  - `src/MillForm.cs`: добавлено взаимоисключение чекбоксов `RestMachining` ↔ `AdaptivePocket` и `ContourPocketFill` ↔ `ContourVCarve`; добавлен режим «Резьбофреза (спираль снизу-вверх)» (`HoleMode == 2`) в `cbGridMode` и `cbCircleMode` с сохранением/загрузкой `ThreadPitch`.
  - `src/SelfTestSuite.cs`: добавлены проверки v7.0.6 (зеркалирование Стороны B в `DxfExporter`, `ThreadMill` в `HoleGrid` и `HoleCircle`).

## v7.0.5 — 2027-01-01
- **Пятая волна (финальная зачистка `NaN`/`Infinity` и чистоты G-кода):**
  - `src/MillForm.cs`: защита от `NaN`/`Infinity` в `ParseM`, `ParseCell` и `FmtM`.
  - `src/ProbeGenerator.cs`: защита от `NaN`/`Infinity` в `ScanForm.ParseVal` (плюс проверка `tb == null`) и в `ParseKernelState` (`WX/WY/WZ/MX/MY/MZ/FEED`).
  - `src/UnifiedWorkspaceForm.cs`: защита от `NaN`/`Infinity` в `ApplySettingsDict` (`wp_w/l/h`, `mach_x/y/z`).
  - `src/SurfaceAutoLeveler.cs`: защита от `NaN`/`Infinity` в `TryParseWord`.
  - `src/PartProject.cs`: заменены круглые скобки `(...)` на `[...]` во всех 5 строках `' ERROR:` в `GenerateHoles` (строгая совместимость с NcStudio 5.5.60).

## v7.0.4 — 2027-01-01
- **Четвёртая волна аудита (4 исправления DXF, ToolLibrary и FastenerHoleDialog):**
  - `src/DxfImporter.cs`: убрано ошибочное зеркалирование `X` при `230=-1` для `LINE` (координаты в WCS) и для 3D `POLYLINE` (`flags & 8`).
  - `src/ToolLibrary.cs`: защита всех числовых полей `ToolPreset.Deserialize` от `NaN`/`Infinity` и запредельных значений.
  - `src/FastenerHoleDialog.cs`: учёт `wp.StockBottomZ` в `throughDepth` для сквозных отверстий DIN 912/7991 и защита от `NaN`/`Infinity` в диалоге.
  - `src/SelfTestSuite.cs`: добавлены 3 проверки v7.0.4 (`LINE 230=-1`, `ToolPreset.Deserialize`, `StockBottomZ` в `FastenerHoleHelper`).

## v7.0.3 — 2027-01-01
- **Третья волна скрупулёзного аудита (3 исправления):**
  - `src/PartProject.cs`: исправлено зеркалирование `ChamferEdgeDir` для `ChamferGeom == 4` в `MirrorOperationGeometryInPlace` (`mirrorX` меняет `2↔3` левая/правая, `mirrorY` меняет `0↔1` нижняя/верхняя).
  - `src/PartProject.cs`: `BuildToolPrograms` теперь получает и прокидывает `EnableSurfaceAutoLevel` в каждый отдельный `.nc`-файл по инструменту.
  - `src/PartProject.cs`: усилена проверка касательности стыков (и замыкания) в `TryComputeOffsetContourPath` — некасательные углы с дугами строго передаются в полигональный оффсет с `round join` + `RemoveSelfIntersectionLoops` (без разрывов и скачков на дугах).
  - `src/SelfTestSuite.cs`: добавлены 3 проверки v7.0.3 (зеркалирование `ChamferGeom == 4`, авто-уровень в `ToolPrograms`, касательность `TryComputeOffsetContourPath`).

## v7.0.2 — 2027-01-01
- **Вторая волна глубокого аудита (5 исправлений геометрии и проверок):**
  - `src/PartProject.cs`:
    - Адаптивная трохоида (`PocketStrategy == 1`): обратный микро-подъём возвращается строго в `posMain` (без врезания в целик на `+0.5*step`), перед финальным чистовым контуром добавлен подъём на `appZ` и чистый переход в угол старта.
    - Резьбофреза (`HoleMode == 2`): исправлен знак дуги захода `lead-in` (`tmSweepSign * Math.PI`) для строго тангенциального стыка со спиралью.
    - Бобышки `BossShape == 0` и `BossShape == 2`: добавлена полная поддержка спирального (`EntryZ == 2`) и рампового (`EntryZ == 1`) врезания (ранее была только для круглой бобышки).
  - `src/SurfaceAutoLeveler.cs`: добавлена коррекция координаты `Z` на дугах `G02/G03` (без изменения `I/J/X/Y/F`).
  - `src/PreFlightChecker.cs`: добавлены проверки `TOOL_GT_HOLE` (внутренняя резьбофреза `ToolD >= HoleD - 0.1`) и `BAD_THREAD_PITCH` (`ThreadPitch < 0.2`).
  - `src/SelfTestSuite.cs`: добавлены 4 новые проверки v7.0.2 (вертикальная трохоида, спираль в `BossShape 0/2`, авто-уровень на `G03`, Pre-Flight для `ThreadMill`).

## v7.0.1 — 2027-01-01
- **Перепроверка v7.0.0 — найдено и исправлено 7 дефектов (включая зарез трохоиды и скобки в G-коде):**
  - `src/PartProject.cs`: ограничены центры дуг адаптивной трохоидальной выборки (`PocketStrategy == 1`) с учётом `rTroc` и `CornerRadius` (устранён зарез стенок кармана); убрано лишнее вертикальное врезание перед V-рампом в `GenerateTextEngrave`; исправлено направление спирали для левой резьбы (`HoleMode == 2`, обе резьбы снизу-вверх: RH=`G03`, LH=`G02`).
  - `src/StockSimulator.cs`: `Simulate()` использует `LocalPreviewSegs`, устранено расхождение координат на повёрнутой детали (`ApplyRotation == true`).
  - `src/SurfaceAutoLeveler.cs`: убраны запрещённые в NcStudio 5.5.60 круглые скобки `(...)` из комментария `AUTO-LEVEL Z-MAP APPLIED [...]`.
  - `src/MillForm.cs`: выведены все недостающие элементы управления v7.0.0 (`chkAdaptivePocket`, `chkContourPocketFill`, `chkContourVCarve`, `chkTextVCarve`) и обновлена подпись «Шаг резьбы P (мм):» при `cbBoreMode == 2`.
  - `src/SelfTestSuite.cs`: усилен `TestV700RoadmapFeatures` проверками границ трохоиды, `VerifyGCodeText` на `SurfaceAutoLeveler`, отсутствия вертикального врезания в V-Carve, `StockSimulator` под углом 25° и левой резьбы `G02`.

## v7.0.0 — 2027-01-01
- **Реализован полный CAM / КИМ Roadmap (приоритеты P1–P3), все автотесты `--selftest-ui` пройдены (ExitCode=0).**
- **P1 — Траектории и оффсет (`src/PartProject.cs`):**
  - Адаптивная / трохоидальная выборка карманов (`PocketStrategy = 1`) с постоянным малым радиальным съёмом `ae <= 0.25·D` и микро-подъёмом по Z на холостом ходе.
  - Истинные дуги `G02/G03` при оффсете `Contour` (`TryComputeOffsetContourPath`): сохранение `Bulge` для круговых и дуговых контуров с `ArcMismatchCount == 0`.
  - Спиральный и рамповый заход (`EntryZ = 1/2`) в `GenerateBoss` и полная выборка произвольных замкнутых DXF-карманов (`ContourPocketFill`).
- **P2 — Симуляция, авто-уровень Z и калибровка щупа:**
  - Новый модуль `src/StockSimulator.cs`: Z-буфер / Dexel 3D-симуляция снятия материала (плоские фрезы, конус 45°, сверло 118°), расчёт снятого объёма, hillshade-карта высот, детектор зарезов на ускоренном ходе `G00` (`RapidGougeCount`), интегрирован в `PreFlightChecker` (`RAPID_GOUGE`) и кнопку «Симуляция» в `UnifiedWorkspaceForm`.
  - Новый модуль `src/SurfaceAutoLeveler.cs`: IDW-интерполяция сетки пробинга Z (`p=2`), дробление длинных отрезков `G01` и авто-коррекция Z в G-коде; чекбокс «Авто-Z» в `UnifiedWorkspaceForm` (`PartProject.EnableSurfaceAutoLevel`).
  - Авто-калибровка диаметра шарика в 1 клик по обеим осям X/Y (`MainForm.ComputeCalibratedBallD`, расширенный диалог `BtnCalib_Click` с кнопкой генерации `meas_x`).
- **P3 — V-Carving, резьбофреза, база режимов:**
  - V-Carving переменной глубины (`VCarveEnabled`, `VCarveAngleDeg`) в `GenerateTextEngrave` (серифные V-заходы/выходы) и замкнутом `Contour` (медиальная глубина).
  - Резьбофрезерование (`HoleMode = 2`, `ThreadPitch`, `ThreadRightHand`, `ThreadInternal`) со спиральным подъёмом снизу-вверх и дуговым входом/выходом; выдержка на дне `G04 P<DwellMs>` для `HoleMode = 1` (зенковка).
  - Расширенная база `src/SpeedsFeedsCalculator.cs`: 7 материалов (+Нержавейка AISI 304, +Композит/FR4), тип/покрытие инструмента (твердосплав, TiAlN/DLC, HSS, одноперая), жёсткость станка (настольный, портальный, промышленный) и обновлённый диалог расчёта.
- **UI, сериализация и тесты:**
  - `src/ProjectSerializer.cs`: формат `7.0` с полной сериализацией всех новых полей v7.0.0 и обратной совместимостью со старыми `.ncproj`.
  - `src/MillForm.cs`: добавлен 3-й режим `cbBoreMode` («Резьбофреза (спираль снизу-вверх)»).
  - `src/SelfTestSuite.cs`: добавлен `TestV700RoadmapFeatures` (P1.1–P3.3 + round-trip `.ncproj`).

## v6.6.0 — 2027-01-01
- **Полный аудит математики, логики, макросов 3D-щупа, КИМ и CAM-ядра (все тесты `--selftest-ui` пройдены: ExitCode=0).**
- **3D-Щуп, макросы и HTA/HTML:**
  - `probe_macros/13..29.nc`: исправлены инвертированные знаки `G904` и отводов `G91 G01` в 15 из 29 готовых макросов (`-X`, `-Y`, `-Z` и вторые стенки наружного центра); в `21_Circle_3Pt_Y+.nc` и `22_Circle_3Pt_Y-.nc` добавлена защита от деления на ноль `IF(ABS(#22)<0.001)`.
  - `src/ProbeGenerator.cs`: `APP_VERSION` синхронизирован с `6.6.0`; возвращены пропущенные кнопки режимов `meas_x` / `meas_y`; исправлена потеря знака при отрицательном шаге `tbAlignStep`.
  - `NcStudio_Probe_Generator.hta`, `NcStudio_Probe_Generator.html`: учёт `noZero` при `probeZFirst`, защита от деления на 0 в `circ_3pt_*`, ограничения `Math.max` для положительных скоростей/диаметра/отвода.
- **Математика КИМ (CMM):**
  - `src/ProbeGenerator.cs`: добавлен `ScanPoint.CompBallR`; `MeasuredFeature.FitCircle2D` (public static) переведён на несмещённую алгебраическую аппроксимацию **Taubin**; добавлена радиальная компенсация шарика (`FitCircleWithRadialComp`) вместо осевого сдвига; многоуровневый цилиндр усредняется по всем слоям (`Slices`); `Kind == 2` вычисляет МНК-плоскость (`PlaneTiltXDeg`, `PlaneTiltYDeg`, истинная неплоскостность); `ScanForm.WriteDxfToFile` экспортирует повёрнутые прямоугольники по `f.Corners`.
  - `src/MillForm.cs`: в `BtnQuickProbe_Click` диаметр отверстия вычисляется по точной окружности `FitCircle2D` от сырых центров шарика `+ 2*rBall`.
- **Ядро CAM и геометрия:**
  - `src/PartProject.cs`: черновые кольца `GenerateRectPocket` теперь соблюдают `CornerRadius` (устранён зарез скруглённых углов); `GenerateChamfer (geom==5)` поддерживает ассоциативную фаску на `Contour`; `ComputeOffsetContour` строит круговые обходы (`round join`) на острых наружных углах и удаляет самопересекающиеся петли (`RemoveSelfIntersectionLoops`); `RestMachining` учитывает `ClimbCut` и делает несколько радиальных проходов; `ExecuteClosedPolyWithTabs` использует 3D-рамп съезда с перемычки, `ComputeContourTabMarkers` учитывает `SetupSide == 1` и `ClimbCut`; `GenerateInternal` отслеживает `ToolNumber`, `ChamferTipD` и выводит `M3 S<rpm>` при смене оборотов; время цикла считается по фактическим подачам `ToolpathSeg.Feed` с учётом меж-операционного подъёма `EmitRapidZ`; `StripDuplicateVertices` и `DxfImporter.NormalizeClosedDuplicate` сохраняют исходящий `Bulge`; синхронизировано зеркалирование `HoleGrid`/`ChamferGeom == 4`.
  - `src/DxfExporter.cs`, `src/SolidModelRenderer.cs`: синхронизирована привязка `HoleGrid` (`FeatureAnchor == 4`), в 3D добавлены вырез отверстий в крышке `Boss`, отображение `Contour (CutSide == 1)` и тёмный просвет для сквозных вырезов.
- **Pre-Flight, режимы резания и лист наладки:**
  - `src/PreFlightChecker.cs`: добавлены проверки `GEN_ERROR`, `ARC_MISMATCH`, `DRILL_ON_MILL`, `CHAMFER_DEPTH`, `TAB_TOO_NARROW`, уточнён `TOOL_GT_POCKET`.
  - `src/SpeedsFeedsCalculator.cs`: минимальные обороты снижены до 800 RPM (защита крупных фрез по стали), добавлена перегрузка с учётом утонения стружки (`stepPct`).
  - `src/SetupSheetExporter.cs`: фильтрация секции 3 по `ActiveSetupSide`.
- **Тестирование:**
  - `src/SelfTestSuite.cs`: добавлен `TestV660MathAndCamAudit` (9 проверок: все 29 макросов, `meas_x`/`meas_y`, радиальная компенсация шарика, МНК-плоскость, скруглённый карман, ассоциативная фаска на `Contour`, `round join` в `ComputeOffsetContour`, смена `M3 S<rpm>`, сохранение `Bulge`).

## v6.5.3 — 2026-12-27
- **Расширенный аудит всей кодовой базы (4 зоны: CAM, Probe/КИМ, UI, C++ Bridge/IO/HTA/HTML, >70 кандидатов → отобраны топ 4×4 = 16 улучшений).**
- **Безопасность (4 изменения):**
  - `NcStudio_Probe_Generator.hta`, `NcStudio_Probe_Generator.html`: `setStatus()` переведён с `innerHTML` на `textContent`/`innerText` (защита от XSS→RCE в HTA); `saveDirectHta()` санитизирует `p_filename` (удаляет разделители путей, блокирует `..` и запрещённые символы, требует `.nc`).
  - `src/NcProbeBridge.cpp` (`NcProbeBridge.dll`): добавлены `PIPE_REJECT_REMOTE_CLIENTS` и DACL (`BuildPipeSecurityAttributes`: SYSTEM/Administrators/текущий пользователь); очистка управляющих ASCII-символов в `SehGetAlarmUtf8()`; проверка `LOAD` на пустой путь, UNC (`\\`/`//`) и `>= MAX_PATH`.
  - `src/UnifiedWorkspaceForm.cs`, `src/ProbeGenerator.cs`: добавлен хелпер `SanitizeFileNameInDir()` с проверкой канонического пути в `BtnSaveByTool_Click` и `BtnOpenNc_Click`; в `MainForm.SendPipeCmd()` добавлены флаги `SECURITY_SQOS_PRESENT | SECURITY_IDENTIFICATION` (`0x00110000`) и проверка полной записи байтов; экранирование `\\` и `\r` в `BtnQuickHomeXY_Click`.
  - `src/PartProject.cs`: защита от `NaN`/`Infinity` в `FmtM()`; запрет управляющих ASCII-символов и токенов `NAN`/`INFINITY` в `VerifyGCodeText()`; лимиты петель в `GenerateHoles()` (`CountX/Y <= 200`, `CircleCount <= 360`, проходы/витки `<= 5000`).
  - `src/SelfTestSuite.cs`: добавлены регрессионные тесты безопасности `17k`–`17n`.
- **Производительность (4 изменения):**
  - `src/StrokeFontEngraver.cs`: предпарсинг шрифта `Glyphs` один раз в `Dictionary<char, PointF[][]>` и лимит `MaxEngraveChars = 256`.
  - `src/DxfImporter.cs`: потоковый `StringReader` вместо `Replace().Replace().Split('\n')` (экономия памяти на x86) и `HashSet<string>` для `SkippedTypes`.
  - `src/PartProject.cs`: 6 компилированных `static readonly Regex` в `VerifyGCodeText()`; `Dictionary` вместо `List.IndexOf` (`O(n²) → O(n)`) в `GroupOperationsByTool` и `BuildToolPrograms`.
  - `src/ProbeGenerator.cs`: кэширование `Brush[] FeatBrushes`, переиспользование `SolidBrush` в Heatmap, `HashSet<int>` для выделенных точек в `ScanForm.RenderPlot()` и троттлинг `Process.GetProcessesByName("NcStudio")` раз в 2.5 с при отключённом pipe.
- **UX и доступность (4 изменения):**
  - `src/SpeedsFeedsCalculator.cs`: `AcceptButton`/`CancelButton`/`KeyPreview`, `AccessibleName`/`ToolTip`, `using` для `dlg`/`ToolTip`, красная подсветка ошибок и блокировка `btnApply` при невалидных числах.
  - `src/PreFlightChecker.cs`: `KeyPreview`, `CancelButton`/`AcceptButton`, `AccessibleName`, `using`, зазор `8px` и `TabIndex` между `btnClose` и `btnProceed`, `ShowItemToolTips` + авторазмер колонки описания.
  - `src/SetupSheetExporter.cs`: `KeyPreview`, `CancelButton`, `AccessibleName`/`ToolTip`, зазоры `6px`, `using` для `dlg`/`Font`/`ToolTip`, явный `MessageBox.Show` при ошибке открытия в браузере вместо пустого `catch { }`.
  - `src/ToolLibrary.cs`: `AccessibleName` на `lstTools` и кнопках, удаление по клавише `Delete`, очистка и отключение редактора/кнопки удаления при `SelectedIndex < 0`.
- **Чистота кода (4 изменения):**
  - `src/SolidModelRenderer.cs`: убран мёртвый тернарник `LineJoin.Round : LineJoin.Round`; выделен `DrawSortedWallQuads()` для устранения дублирования между `DrawExtrudedWalls` и `DrawChamferBevel`.
  - `src/MillForm.cs`: удалены мёртвые write-only поля `localPreviewSegs`, `lastCutDepth`, `lastCutToolD`; добавлено пропущенное обновление `tbTextToolD`/`tbTextPassZ` в `ApplyToolPreset`.
  - `src/ProjectSerializer.cs`: выделен `ParseDoubleValue()`, атомарная запись `.tmp` → replace в `SaveProject()`, `StringReader` и предвыделенный `StringBuilder` в `DeserializeFromString`/`SerializeToString`.
  - `src/DxfExporter.cs`: использование `AppendPair()` в заголовке `BuildDxf()` и защита от `NaN`/`Infinity` в `F(double)`.

## v6.5.2 — 2026-12-27
- **Безопасность (4 изменения):**
  - `src/ProjectSerializer.cs`: ограничение размера `.ncproj` (16 МБ), лимиты `OpCount` (2000) и `ContourVertCount` (50000), защита от `NaN`/`Infinity` в `ParseD`, `Fmt` и вершинах контура.
  - `src/DxfImporter.cs`: ограничение размера DXF (32 МБ) и числа пар групп (1 000 000), защита от `NaN`/`Infinity` в `ParseD`.
  - `src/SetupSheetExporter.cs`: экранирование одинарной кавычки (`&#39;`) в `HtmlEsc`, уникальное имя временного файла `ncstudio_setup_<guid>.html` через `FileMode.CreateNew` и запуск с `UseShellExecute = true`.
  - `src/ProbeGenerator.cs`: защита от CSV Formula Injection (CWE-1236) через `ScanForm.SanitizeCsvField` для текстовых полей (`fn`, `DirTag`) в `WriteCsvToFile`.
  - `src/SelfTestSuite.cs`: добавлены регрессионные тесты безопасности `17g`–`17j`.
- **Производительность (4 изменения):**
  - `src/DxfImporter.cs`: пространственный хэш 3×3 в `ChainLooseSegments` с квадратами расстояний и `backChain.Add()` + `Reverse()` (O(n²) → O(n)).
  - `src/PartProject.cs`: переиспользование буфера `bt[]` in-place в превью доработки вместо выделения третьего полнокадрового массива `bo[]` (~33% меньше пиковых аллокаций).
  - `src/MillForm.cs`: кэширование статических `Pen` и `ToolpathPassOrder` в `DrawToolpathPasses2D`/`DrawToolpathPasses3D` (минус 4 нативных `Pen` и 1 `int[]` на кадр).
  - `src/UnifiedWorkspaceForm.cs`: кэширование статических `Pen`, `Brush`, `Font` и массивов в `DrawDimLine`, `DrawTriad2D`, `DrawGizmo3D` (~30–50 хендлов на перерисовку).
- **UX и доступность (4 изменения):**
  - `src/ToolLibrary.cs`: `KeyPreview`, `CancelButton` (Escape), подсказки `ToolTip` с освобождением ресурсов, подтверждение сброса и инлайн-валидация числовых полей.
  - `src/MillForm.cs` (`ContourPointsDialog`): `KeyPreview`, `AcceptButton`/`CancelButton`, подсказки `ToolTip`, `AccessibleName` для таблицы вершин, удаление строки по `Delete` и подсветка ошибок в ячейках.
  - `src/UnifiedWorkspaceForm.cs`: `AccessibleName` и `ToolTip` на кнопках `▲`, `▼`, `Дубл.`, `Удал.`, `↶`, `↷`, горячие клавиши `Delete` и `Ctrl+D`, уведомление в статус-баре с подсказкой `Ctrl+Z`.
  - `src/ProbeGenerator.cs` (`ScanForm.InitScanUI`): `AccessibleName` и `ToolTip` на компасе замеров и элементах управления.
- **Чистота кода (4 изменения):**
  - `src/MillForm.cs`: удалён неиспользуемый приватный метод `RenumberRows()`.
  - `src/ProbeGenerator.cs`: удалён неиспользуемый приватный метод `MakeActionBtn(string, int, int, int, Color)`.
  - `src/DxfExporter.cs`: выделены `AppendPair()`, `AppendEntityHeader()`, `NormalizeDeg()` для устранения дублирования в `AddLine`/`AddCircle`/`AddArc`.
  - `src/SetupSheetExporter.cs`: выделен хелпер `PromptAndSave()` для устранения дублирования сохранения `.html` и `.txt`.

## v6.5.1 — 2026-12-27
- **Безопасность (`src/PartProject.cs`, `src/SelfTestSuite.cs`):** в `PartProject.ToAsciiSafe` добавлена очистка управляющих ASCII-символов (`c < 32 || c == 127` → пробел), чтобы строки `op.Name` и `op.EngraveText` (в т.ч. из `.ncproj`) не могли внедрить произвольные строки G-кода через `\r`/`\n`; добавлен регрессионный тест `17f`.
- **Производительность (`src/SolidModelRenderer.cs`):** в `DrawExtrudedWalls` и `DrawChamferBevel` переиспользуются единые `SolidBrush` и `Pen` вместо создания/удаления GDI+-хендлов на каждый квад; в `Render3D` спроецированные контуры вырезов (`cutoutLipPts`) кэшируются и переиспользуются для заливки и обводки рёбер.
- **UX и доступность (`src/FastenerHoleDialog.cs`):** добавлены `AcceptButton`/`CancelButton`/`KeyPreview`, фокус на выборе размера (`ActiveControl = cbSize`), `ToolTip`-подсказки для полей `X`, `Y`, `Верх Z`, `Фреза D`, инлайн-валидация с подсветкой ошибочных полей и гарантированное освобождение `Form`/`ToolTip` через `using`.
- **Чистота кода (`src/DxfImporter.cs`):** 4 дублирующихся инлайн-расчёта евклидова расстояния заменены на вызов существующего хелпера `Dist()`.

## v6.5.0 — 2026-12-23
- **Уровень верха операции `Верх Z / Уступ` (`StartZ`):** добавлено поле `StartZ` для всех операций (утопленные бобышки, ступенчатые карманы, отверстия на дне кармана), автоматическое наследование `StartZ` ассоциативными фасками, генерация G-кода без резания воздуха (с безопасным `SafeZ` выше `ZTop + StockTopZ`) и корректный 3D-рендер уступа в `SolidModelRenderer.cs`.
- **Сохранение/открытие проекта (`.ncproj`) и автосохранение (`src/ProjectSerializer.cs`):** полная сериализация заготовки с припусками, всех операций, фасок, `StartZ`, мостиков, сторон, текста и библиотеки инструментов; автоматическое сохранение `last_project.ncproj` при закрытии и восстановление при запуске.
- **Перемычки (Tabs / Мостики) в операции `Контур`:** задание количества (`0..8`), ширины и высоты мостиков с генерацией подъёма/опускания Z на последних слоях контура и отображением маркеров в 2D/3D.
- **Проверка безопасности перед пуском (`src/PreFlightChecker.cs`):** автоматическая проверка `SafeZ` vs `ZTop + StockTopZ`, сквозного пробоя `StartZ + Depth > Thickness`, диаметра фрезы относительно отверстия/паза/кармана/радиуса угла, `S=0` и завышенной подачи врезания `Fz`; индикатор-кнопка в шапке и диалог предупреждения перед пуском.
- **Дублировать / Зеркало X / Зеркало Y:** зеркалирование и дублирование операций относительно центра заготовки вместе с привязанными ассоциативными фасками.
- **Симулятор прохода (Backplot):** ползунок `0–100%` с кнопками `▶/⏸` и `↺` и отрисовкой текущего положения фрезы в 2D и 3D.
- **Быстрый калькулятор режимов резания (`src/SpeedsFeedsCalculator.cs`):** расчёт `S`, `Fxy`, `Fz`, `Fentry`, `ap` для Алюминия (Д16Т/АМг), Стали, Пластика, Фанеры/Дерева и Латуни/Меди по диаметру `D` и числу зубьев `z` с подстановкой в операцию.
- **`Ctrl+Z` / `Ctrl+Y` (Отмена / Повтор):** стек снимков `PartProject.Clone()` до 50 шагов + кнопки `↶`/`↷`.
- **Умная сортировка по инструменту:** кнопка «По фрез.» (`GroupOperationsByTool`) группирует одинаковые фрезы подряд с сохранением технологического порядка (торцовка → черновая → доработка → гравировка → фаска) и сторон.
- **Отверстия под стандартные винты (`src/FastenerHoleDialog.cs`):** быстрое добавление соосного сквозного отверстия + цековки (DIN 912) или ассоциативной зенковки 90° (DIN 7991) для M3–M10 (`+Винт`).
- **Лист наладки (`src/SetupSheetExporter.cs`):** генерация и просмотр сводной карты наладки (сырая заготовка с припусками, база `G54`, порядок запуска `.nc` по инструментам, режимы, время, Pre-flight) с сохранением в `.html` и `.txt`.
- **Маркировка / Гравировка текста (`CamOpKind.TextEngrave`, `src/StrokeFontEngraver.cs`):** однолинейный гравировальный шрифт (латиница, кириллица, цифры, знаки) с учётом `StartZ`, высоты, угла, зеркала, 2D/3D-превью и G-кода.
- **Двусторонняя обработка (Установ 1 / Установ 2):** принадлежность операции к стороне A / B (`SetupSide = 0/1`), ось переворота `FlipAxis` (по X / по Y), автоматическое зеркалирование координат стороны B при генерации УП и разделение файлов `S1_` / `S2_`.
- **Экспорт 2D-контуров детали в DXF (`src/DxfExporter.cs`):** сохранение геометрии заготовки и всех элементов проекта (карманы с `CornerRadius`, бобышки, отверстия, пазы, контуры, текст) в валидный ASCII R12 `.dxf`.
- **Автоподхват реального припуска со щупа:** кнопка «Замер Z+ щупом» в карточке заготовки подхватывает текущий измеренный `Z` (DRO / КИМ) в `WorkpieceSpec.StockTopZ`.
- **Автотесты (`src/SelfTestSuite.cs`):** добавлены исчерпывающие тесты v6.5.0 (`TestV650Features`) по всем 15 пунктам + аудит вёрстки `TextEngrave` на `980×600`.

## v6.4.0 — 2026-12-23
- **Чистый векторный 3D CAD-рендерер (`src/SolidModelRenderer.cs`):** пиксельная карта высот (`LockBits`) полностью заменена на векторный рендер напрямую в `Graphics` с `SmoothingMode.AntiAlias`. Единая верхняя грань через `GraphicsPath(FillMode.Alternate)`, чёткие CAD-рёбра, векторные наклонные 45°-фаски с бликом, бобышки `Boss` (все 3 формы с `CornerRadius` и фасками `0/3/8`), полупрозрачный янтарный каркас припусков сырой заготовки.
- **2-этапный рабочий процесс (`1. Модель` | `2. Обработка`):** вверху Зоны 1 добавлен переключатель этапов; в режиме `1. Модель` траектории скрыты, при переходе к `2. Обработка` включаются линии G-кода и пересчёт УП.
- **Независимое скрытие траектории одной операции (`ShowToolpath` + `ToolpathSeg.OpId`):** добавлена кнопка `👁 Траект.` под списком операций (префикс `[—]`, без отключения `Enabled` и без смены выделения); исправлено перепрыгивание выбора в `lstProjectOps.ItemCheck`.
- **Припуски заготовки и терминология осей:** в `WorkpieceSpec` добавлены `StockTopZ`, `StockBottomZ`, `StockSideX`, `StockSideY` и `GetStockBounds(...)`; торцевание (`FaceMill`) начинается с `ZTop + StockTopZ`; поля припусков добавлены в `gbWorkpiece` с янтарным пунктиром на 2D-чертеже. Все подписи `Высота Y` заменены на `Длина Y` (высота — только `Z`).
- **Автотесты (`src/SelfTestSuite.cs`):** добавлены тесты v6.4.0 (`GetStockBounds`, `ShowToolpath` + `ToolpathSeg.OpId`, `FaceMill` от `StockTopZ`, векторный `SolidModelRenderer`, отсутствие `Высота Y`, переключатель этапов, аудит вёрстки на `980×600` и `1240×750`); `--selftest-ui` проходит на 100%.

## v6.3.0 — 2026-12-23
- **Операция «Бобышка / Экструд» (`CamOpKind.Boss = 8`):** добавлена выборка материала снаружи выступа (`BossShape`: `0` — прямоугольник с `CornerRadius`, `1` — круг по `HoleD`, `2` — повёрнутый паз/овал) с ограничением зоны `BossClearMargin` и чистовым проходом стенки; кнопка `+Бобышка` в дереве проекта, панель `pnlOpBoss` в инспекторе и 2D-отрисовка со штриховкой выступа.
- **Внешняя фаска паза (`ChamferGeom == 8`) и ассоциативность с `Boss`:** `SyncAssociativeOperations()` автоматически связывает фаску с родительской бобышкой (`ChamferGeom = 0 / 3 / 8`) и переносит её координаты, `CornerRadius` и `SlotAngleDeg`.
- **Твёрдотельный 3D-рендер (`src/SolidModelRenderer.cs`):** добавлен быстрый программный рендерер карты высот `160×160` (`LockBits + Marshal.Copy`, буфер глубины `zBuf`, нормали Lambert + Blinn-Phong блик, отображение заготовки, бобышек, карманов, отверстий и реальных 45° фасок) с режимом `fastPreview` при вращении/пане и точной синхронизацией проекции с 3D-траекториями и гизмо.
- **Переключатели вида в `pnlVisHeader`:** добавлены чекбоксы `Твёрдое 3D` и `Траектории` с `AutoSize` и подсказками.
- **Автотесты (`src/SelfTestSuite.cs`):** добавлены тесты v6.3.0 (3 формы `Boss`, ассоциативная фаска `0/3/8`, дымовой тест пикселей `SolidModelRenderer`, проверка чекбоксов и вёрстки `pnlOpBoss` на `980×600` и `1240×750`); `--selftest-ui` проходит на 100%.

## v6.2.0 — 2026-12-23
- **Собственный 9-точечный якорь элемента (`FeatureAnchor`):** добавлено поле и расчёт габаритов/центра `GetFeatureSize` / `GetEffectiveCenterOffset` в `PartProject.cs`; вторая матрица 3×3 «Якорь детали» в `MillForm.cs` позволяет выравнивать любой угол/грань детали в любую точку заготовки.
- **Скругление углов (`CornerRadius`) и фаска паза (`ChamferGeom == 7`):** карман и прямоугольные фаски поддерживают реальные дуги `G02/G03` на углах (`ArcMismatchCount == 0`); добавлена фаска по контуру паза со смещением внутрь и дугами 180°.
- **Ассоциативная фаска (`ParentOpId`):** фаска привязывается к карману, пазу, отверстию, торцеванию, контуру или заготовке; `SyncAssociativeOperations()` автоматически переносит сдвиги, якорь, `CornerRadius` и `SlotAngleDeg`. В инспекторе добавлен выбор родителя с блокировкой унаследованных полей, в дереве проекта — кнопка `+Фаска к эл.`.
- **Локальная доработка углов (`RestMachining`):** генерация траектории доработки 4 углов кармана после большей фрезы (`PrevToolD > ToolD + 0.05`), поля в `MillForm.cs` и кнопка `+Доработка` в дереве проекта.
- **Разделение УП по инструментам без `M00`:** `CamGenResult.ToolPrograms` формирует отдельные валидные `.nc` файлы (`G90 G17`, `M30`, без `M00`) на каждый инструмент; `PauseOnToolChange` по умолчанию `false`. Над G-кодом добавлен выбор программы и кнопка «Сохранить по инстр.».
- **Оси XYZ и интерактивность 2D-чертежа:** добавлены триада `X/Y/Z` и перекрестие `G54` в 2D, вращающийся 3D-гизмо в 3D/Карте Z, перетаскивание операций ЛКМ с магнитным прилипанием (откл. `Alt`) и сдвиг стрелками (`1.0 / 10.0 / 0.1 мм`).
- **Исправления шапки и ID:** чекбоксы `pnlVisHeader` переведены на `AutoSize` с `ToolTip`, `Z×3` переименован в `Рельеф Z×3`, исправлен расчёт высоты обёрнутой `flpVisRow2`; исправлено наложение `lblAnchorLink` на 1 px в `MillForm.cs` и дублирующиеся `Id = 1` в `CamOperation.CreateDefault` / `PartProject.AddOperation`.
- **Автотесты (`src/SelfTestSuite.cs`):** добавлены тесты v6.2.0 (`FeatureAnchor`, ассоциативность, `CornerRadius = 5`, `ChamferGeom == 7`, `RestMachining`, `ToolPrograms`, `pnlVisHeader`); `--selftest-ui` проходит на 100%.

## v6.1.2 — 2026-12-23
- **Найдена и исправлена настоящая причина наложения панелей в `MillForm` при первом открытии вкладки `Проект`:**
  - В WinForms свойство `child.Visible` возвращает `false`, пока скрыта родительская вкладка (`pnlTabWorkspace`). `EnsureEmbeddedWorkspaceForm()` строил `MillForm` до показа вкладки, поэтому `RelayoutLeftPanel()` пропускал `pnlToolRow`, `pnlOpOffset` и `cbLocalOrigin` — все они оставались на `Top = 54` и наезжали на панель операции.
  - Теперь `RelayoutLeftPanel()` опирается только на логические флаги (`hostedMode`, `showLocalOrigin`), а не на `.Visible`, и дополнительно вызывается в `OnVisibleChanged` и `SelectInspectorMode(false)`.

## v6.1.1 — 2026-12-23
- **Исправлено жёсткое наложение панелей в инспекторе фрезеровки (`src/MillForm.cs`):**
  - Причина: вызов `pnlLeft.AutoScrollPosition = new Point(0, 0)` внутри `SuspendLayout` в `RelayoutLeftPanel()` оставлял `cbOp.Bottom` смещённым, из-за чего `pnlOpOffset` и `pnlOpGrid` (и другие панели операций) наезжали друг на друга.
  - Исправление: все блоки инспектора теперь строго раскладываются по кумулятивному `y += ctrl.Height + gap` от текущего `pnlLeft.AutoScrollPosition.Y`, а сброс скролла перенесён в `LoadOperation(...)` до `UpdateOpVisibility()`.

## v6.1.0 — 2026-12-22
- **Исправлены наложения контролов в инспекторе фрезеровки и шапке превью:**
  - В `MillForm` (`HostedMode`) включён `pnlLeft.AutoScroll = true` с нижним отступом и сбросом `AutoScrollPosition` перед перекомпоновкой — панели режимов и спойлер «Дополнительно» больше не наезжают и не обрезаются.
  - В `UnifiedWorkspaceForm` верхняя панель `pnlVisHeader` разделена на 2 чистые неперекрывающиеся строки (Строка 1: `2D Чертёж | 3D Сборка | Карта Z | G-код (.nc)` + `1:1`; Строка 2: `Размеры | Недорез | Станок | Z×3 | КИМ | Весь проект`).
- **Синхронизация 9-точечной матрицы привязки и кнопок центрирования (`src/MillForm.cs`):**
  - Исправлен двойной учёт `BaseX/BaseY` в `ApplyAnchorPresetToOffset`.
  - Кнопки `По центру`, `Центр X`, `Центр Y`, загрузка операции и ручной ввод `X/Y` теперь синхронно подсвечивают соответствующий кубик матрицы `3×3` (или показывают `Точка: Своя`).
- **Исправлены выносные размерные линии на 2D-чертеже (`src/UnifiedWorkspaceForm.cs`):**
  - Добавлены пунктирные выносные линии от реальных кромок заготовки и геометрического центра выбранной операции; размеры `X` (сверху) и `Y` (слева) вынесены за контур детали и не перекрывают траекторию; добавлено перекрестие в центре операции.
- **Добавлены габариты станка (`src/PartProject.cs`, `src/UnifiedWorkspaceForm.cs`):**
  - Поле `Поле станка (мм): X / Y / Z` в инспекторе `Заготовка` с сохранением в `probe_settings.ini`, отображение контура стола на 2D-чертеже (переключатель `Станок`), проверка выхода траектории/детали за пределы станка (`⚠ >Станок!`) и предупреждение перед запуском.

## v6.0.1 — 2026-12-22
- **Устранены лаги, фризы и задержки при переключении вкладок и режимов:**
  - Добавлен `MainForm.SetRedraw(Control, bool)` (`WM_SETREDRAW`): переключение вкладок `MainForm.SwitchTab`, подрежимов `КИМ / Проект`, инспектора `Заготовка / Операция` и вкладок `2D / 3D / Карта Z / G-код` теперь выполняется атомарно в 1 кадр без каскадной перерисовки.
  - В `MillForm` (`HostedMode`): убрана двойная генерация `GenerateSingle(...)`, лишние аллокации `restBitmap` и запись скрытого `tbMillCode.Text` при каждом редактировании/выборе операции — полную генерацию выполняет только `UnifiedWorkspaceForm`.
  - В `UnifiedWorkspaceForm`: ленивое обновление `tbProjectCode.Text` (`projectCodeDirty`) — скрытый многострочный `TextBox` G-кода больше не тормозит UI при работе на чертеже; `Сохранить / Копировать / Пуск` берут свежий G-код напрямую из `lastGenResult`.
  - В `MillForm.UpdateOpVisibility()` добавлены `SuspendLayout / ResumeLayout(true)`.
  - Интервал `droTimer` увеличен с `50 мс` до `120 мс` (плавные ~8.3 fps при снижении нагрузки на UI-поток более чем вдвое).

## v6.0.0 — 2026-12-22
- **Редизайн «Проект и Фрезеровка» в 3-зонный CAM-интерфейс (`src/UnifiedWorkspaceForm.cs`):**
  - **Зона 1 (слева — дерево проекта):** выбор заготовки (`Заготовка: W×L H`), доступ к библиотеке инструментов (`Инструменты (N)`), компактная сетка `+Отв./+Сетка/+Круг/+Паз/+Карм./+Фаска/+Торц./+Конт./+DXF` и список операций с бейджем инструмента `[T#]`.
  - **Зона 2 (центр — чертёж на всю высоту + вкладка `G-код`):** переключение **`2D Чертёж | 3D Сборка | Карта Z | G-код (.nc)`** (G-код больше не съедает место у чертежа во время проектирования).
  - **Зона 3 (справа — контекстный инспектор):** показывает либо параметры **Заготовки**, либо редактор выбранной **Операции** без вертикальной «простыни» и лишнего скролла.
- **Живые размерные линии и интерактивный 2D-чертёж (в стиле ShopMill / Easel):**
  - Выносные размерные стрелки на 2D-чертеже (габариты заготовки, отступы от края, диаметры, шаг сетки) с **оранжевой подсветкой активного поля** при фокусе ввода.
  - Клик ЛКМ прямо по отверстию/пазу/карману на 2D-чертеже выделяет соответствующую операцию и открывает её в инспекторе.
- **Библиотека инструментов (`src/ToolLibrary.cs`):**
  - Сохранение/загрузка пресетов фрез и свёрл (`T#`, тип, `D`, `d0`, `S`, `Fxy`, `Fz`, `Fподв`, `ap`, шаг `%`) в `probe_settings.ini`, выбор одной строкой в операции с автоподстановкой режимов.
- **9-точечный якорь привязки (`src/MillForm.cs`):**
  - Матрица `3×3` (4 угла, 4 середины сторон, центр) для мгновенной привязки операции к краям или центру заготовки.

## v5.6.1 — 2026-12-22
- **Исправлено авторастягивание и фризы при изменении размера окон:**
  - `UnifiedWorkspaceForm`: зафиксирована ширина левой панели (`splitOuter.FixedPanel = Panel1`) и нижнего окна G-кода (`splitRight.FixedPanel = Panel2`), чтобы при разворачивании/ресайзе всё свободное место уходило в холст 2D/3D-превью; добавлены `Anchor = Left | Right` на карточки `gbWorkpiece`, `gbProjectOps`, `lstProjectOps` и `pnlOpEditorHost`, включена двойная буферизация и проверка перед повторной установкой `Top`/`Height`.
  - `ScanForm` (`HostedMode`): добавлены `Anchor` на `gbMan`, `gbGrid` и `lvPoints`; в `ResizeLvPointsLastColumn()` добавлена защита от рекурсивного цикла перерисовки (`Math.Abs(...) <= 1`).
  - `MainForm`: включена двойная буферизация и пропуск перерисовок `droTimer` во время активного перетаскивания границ окна (`ResizeBegin` / `ResizeEnd`).
- **Центрирование операций на заготовке (`MillForm`):**
  - В блок `Смещение от базы X / Y` добавлены кнопки **`По центру`**, **`Центр X`** и **`Центр Y`**, которые автоматически учитывают режим привязки заготовки (`Центр` / `Левый нижний угол`), привязку самой операции и полный габарит сетки отверстий (`HoleGrid`).

## v5.6.0 — 2026-12-21
- **Объединение `2. КИМ / Обмер` и `3. Фрезеровка` в единое рабочее пространство (`UnifiedWorkspaceForm`, `MainForm`):**
  - В шапке вместо трёх вкладок оставлены две: **`1. 3D-Щуп`** и **`2. КИМ • Проект • Фрезеровка`** с быстрым переключением подрежимов **`КИМ / Обмер`** ↔ **`Проект и Фрезеровка`** и единым 2D/3D/Z-холстом и консолью G-кода.
- **Проектирование детали и единый CAM-движок (`PartProject`, `CamProjectGenerator`, `DxfImporter`):**
  - Задание заготовки вручную, по углам или прямым переносом из обмера КИМ (`→ В заготовку` / `→ В проект`, включая корректную обратную ротацию координат для повёрнутой детали).
  - Многооперационный проект (`Операции проекта`): одиночные отверстия, сетка отверстий (`X×Y`), отверстия по окружности (`PCD`), пазы (прямые и под углом), прямоугольные карманы, фаски 45°, торцовка плоскости и произвольные контуры (табличный редактор `(X, Y, Bulge)` и импорт ASCII DXF через `DxfImporter`).
  - Генерация и предпросмотр общей программы `.nc` со строгой проверкой смены инструмента `(ToolCategory, ToolD)` с паузой `M00`/`M801` и текстовым верификатором координат и дуг `G02/G03 I/J` (`CamProjectGenerator.VerifyGCodeText`).
- **Ревизия интерфейса `MillForm` (R3) и перекомпоновка `ScanForm`:**
  - Устранены дублирующиеся селекторы привязки (`Привязка X/Y:`), переименованы непонятные кнопки и поля (`Взять DRO`, `Сброс 0,0,0`, `Замер ∠`, `Подача обмера XY / Z`, `Площадка кончика (мм)`, `Выход кончика ниже Z (мм)`, `Высота подвода Z (+мм)`, `Выхаживание дна (круг)`, `Дуги G02/G03 I/J`), редкие настройки вынесены в сворачиваемый блок **`Дополнительно`**.
  - Левая панель `ScanForm` перекомпонована вертикально с 2-рядной нижней панелью без наложений и обрезания.
- **Расширенный самотест `--selftest-ui` (`SelfTestSuite`):** сквозная проверка 2-вкладочной навигации, отсутствия наложений/обрезания контролов при `980×600` и `1240×750`, переноса КИМ→Проект, всех 8 операций, DXF-импорта и верификатора G-кода.

## v5.5.0 — 2026-12-21
- **Автозамер угла поворота детали (`∠` по 2 касаниям) в `MainForm` и `MillForm`:**
  - Во вкладке `3D-Щуп` режимы `align_yp` / `align_xp` после завершения автоматически вычисляют угол перекоса детали `∠`, отображают его в статусе, пишут в `Журнал` и передают во `Фрезеровку` (`ApplyProbedPartAngle`).
  - В `MillForm` (`База G54`) добавлена кнопка **`∠`** (диалог `Замер угла поворота детали (2 касания)` для всех 4 граней `Y+`/`Y-`/`X+`/`X-` с автоотводом, шагом и поддержкой `autoSim`).
  - При 4-точечном замере прямоугольника/кармана с активным поворотом `∠` измеренные габариты автоматически корректируются на `cos(∠)`.
- **Самотест `--selftest-ui`:** добавлены проверки `ComputeEdgeAngleDeg` по всем 4 граням (`+12.000°`), `ApplyProbedPartAngle` и коррекции габаритов на `cos(∠)`.

## v5.4.1 — 2026-12-21
- Отображение карты покрытия и недореза (`Недорез`) добавлено в **3D-превью по умолчанию** (`MillForm`): `restBitmap` проецируется прямо на верхнюю плоскость заготовки `z = zTop` и вращается вместе с деталью, добавлена легенда `Обработано / Недорез`.
- Укорочена подпись покрытия в `lblCodeStats` (`Покр / Недор`), чтобы не обрезалась на ширине `1280 px`.

## v5.4.0 — 2026-12-21
- **Математический аудит и исправление дуг (`G02/G03`) во всех 4 операциях `MillForm`:**
  - В `EmitArcSegments` добавлена строгая проверка инвариантов дуги (`arcMismatchCount` / `lastArcMismatch`): совпадение `(cx, cy)` со стартовой точкой на окружности `< 1e-3`, а также совпадение `rStart`, `rEnd` и `r` после поворота `G02/G03 I/J`.
  - **Исправлен `GenerateFaceMill`:**
    - При `entryZ == 2` (спираль) и `leadType == 0/1` убран лишний `G00` в `(inSx, inSy)` / `G00 Z appZ` перед переездом к спирали.
    - Переходы **180° (`leadType == 0`)**: при `overX == 0` прямые сегменты укорачиваются так, чтобы дуга разворота оставалась строго внутри `[sxLeft..sxRight]`; при `overX > 0` учитывается доступный вылет `overX`. При слишком узкой заготовке выполняется безопасный прямой переход по Y.
    - Входная и выходная дуги **90° (`leadType == 0`)** ограничены по радиусу доступным полем `min(rTool + overX, rTool + overY)` без неожиданных вылетов; при `entryZ == 1` (рампа) длина рампы ограничена началом следующего разворота.
  - **Исправлен `GenerateHelicalBore`:** при `entryZ == 0` и `leadType == 2` убран повторный `G00` в `(baseX + rPath, baseY)` на 2-м и последующих слоях.
- **Визуализация покрытия и недореза (`Недорез`) в `MillForm`:**
  - Добавлен чекбокс `chkShowRest` (`"Недорез"`, по умолчанию включён, сохраняется в `probe_settings.ini` как `mill_show_rest`) рядом с `1:1` и `3D` с tooltip.
  - Запоминается активный диаметр фрезы (`lastCutToolD`) для всех 4 операций.
  - Быстрая офлайн-растеризация покрытия (`160×160` в локальных неповернутых координатах детали с учётом поворота `partAngleDeg` при отрисовке `g.DrawImage`): обработанная область — полупрозрачный зелёный, недорез — полупрозрачный красный.
  - Вывод точных `%` покрытия и недореза в HUD 2D/3D, в `lblCodeStats` (зелёным при `< 0.5%`, оранжево-красным при `>= 0.5%`) и легенда `■ Обработано  ■ Недорез` в 2D.
- **Расширенный `--selftest-ui`:**
  - Матрица проверки инварианта дуг (`arcMismatchCount == 0`) по всем операциям (`ChamferRect`, `ChamferPocket`, `ChamferHole`, `ChamferEdge`, `FaceMill`, `HelicalBore`, `RectPocket`) × `entryZ` (`0/1/2`) × `leadType` (`0/1/2`) × `G02/G03` (`false/true`) × поворот (`0°/15°`).
  - Проверки недореза `FaceMill` (`over=0` → `> 0%`, `over=0.6*D` → `< 0.5%`) и `RectPocket` (`> 0%` в углах).

## v5.3.1 — 2026-12-20
- Исправлено обрезание единицы измерения `мм` справа от поля `Толщина H` в блоке `База G54` (`MillForm`).

## v5.3.0 — 2026-12-20
- **Исправлены кнопка и диалог `По углам` в `ScanForm`:**
  - Расширена кнопка `btnCorners` (`Width = 86`), подпись `"По углам"` больше не обрезается; окно `ShowCornersDialog` расширено до `540 px`, подсказка `lblHint` (`512 px`) отображается полностью до `"∠)."`.
  - Чётко подписаны все 4 угла: `Угол 1 (X- Y- / Лев.низ)`, `Угол 2 (X+ Y+ / Прав.верх)`, `Угол 3 (X+ Y- / Прав.низ)`, `Угол 4 (X- Y+ / Лев.верх)` без наложений.
  - Диалог вынесен в общий статический метод `ScanForm.ShowCornersDialog(...)` для переиспользования в `MillForm`.
- **`По углам` в `MillForm` (`gbSource`):**
  - Добавлена кнопка **`По углам`** рядом с `► Замерить щупом`; при подтверждении заполняются `tbBaseX/Y/Z`, габариты активной операции (Фаска прямоуг. / Торцовка / Карман), `tbPartAngle` (автоматически включается `chkApplyAngle` при `|∠| > 0.05°`), очищаются старые точки и сохраняются реальные угловые точки.
- **Опциональный поворот детали (`Поворот ∠`) в `MillForm`:**
  - Добавлены чекбокс `chkApplyAngle` (`"Поворот ∠:"`) и поле `tbPartAngle` (`mill_apply_angle` / `mill_part_angle` в `probe_settings.ini`), автозаполнение при переносе из `ScanForm` или через `По углам`.
  - При активном повороте поворачиваются все координаты G-кода (`EmitRapidXY`, `EmitCutXY`, `EmitCutXYZ`, `EmitArcSegments` — включая центры дуг `arcCx, arcCy` и углы старта для точных `G02/G03 I/J`), а также все сегменты превью и 3D-каркас заготовки вокруг `(baseX, baseY)`.
  - В шапку G-кода пишется `' PART ROTATION = <deg> DEG AROUND (baseX, baseY)`, активный угол отображается в `lblChCalc`, `lblMillStatus`, `lblCodeStats` и HUD превью.
- **Реактивная база G54 `X / Y / Z`, толщина детали `H` и глубина кармана:**
  - Уточнена подпись `База G54 (X/Y, Z верха):`, добавлены tooltip для `tbBaseX/Y/Z`.
  - В 2D и 3D превью рисуются маркер `G54 0,0`, пунктирный вектор смещения к `(baseX, baseY)` и строка HUD `База: X=.. Y=.. Zверх=.. H=..`.
  - Добавлено поле `Толщина H (мм):` (`tbPartThick`, по умолчанию `10.0`, `mill_part_thick` в `probe_settings.ini`), в 3D-виде рисуется каркасный объём заготовки от `zTop` до `zTop - H`, при превышении глубины реза выводится предупреждение `⚠ Рез глубже толщины детали H!`.
  - В `pnlOpPocket` подпись переименована в `Глубина кармана Z (мм):` без обрезки.
- **Изоляция точек обмера от тестовой детали:** `millProbePoints` автоматически очищается при смене операции, геометрии или ручном изменении габаритов.
- **Самотест `--selftest-ui`:** добавлены проверки реактивности `tbBaseX/Y/Z`, поворота `chkApplyAngle` на `15.0°` (включая `G02/G03 I/J`), расчёта повёрнутого прямоугольника по 4 углам (`BL/TR/BR/TL`), а также доступности/работы `tbPartThick` и `tbPocketDepth`.
- **Исправление по QA:** в `MeasuredFeature.Recalculate` расчёт по 3–4 углам переведён на явные пары сторон по меткам `Угол1..4` (`BL/TR/BR/TL`) вместо диагонали `P1→P2`; в `ShowCornersDialog` расширена кнопка подтверждения (`190 px`); в `gbSource` разведены подпись `Поворот ∠:` и поле угла.

## v5.2.0 — 2026-12-20
- **Универсальный `G02/G03 I/J` во всех операциях `MillForm`:**
  - Чекбокс `chkUseG02G03` (`G02/G03 I/J`) теперь всегда активен и кликабелен во всех 4 операциях и геометриях.
  - `EmitArcSegments` генерирует нативные `G02/G03 X Y [Z] I J F...` для всех дуг ≤ 360° (плоских и винтовых); дуги > 360° автоматически разбиваются на полные витки + остаток.
  - Передача `useG02` включена во все вызовы дуговых подводов/отходов, окружностей, спиралей и полукруглых переходов.
- **Полноценные дуговые заходы/отходы и Z-входы во всех 4 операциях `MillForm`:**
  - `ExecuteClosedPolyWithStrategy`: настоящие касательные дуги 90° (`По дуге (R)`) на вход и выход (с безопасным ограничением радиуса внутри кармана), явный прямой подвод (`По прямой (L)`) и вход без подвода, согласованная работа с `entryZ = 0/1/2` и полным 3D-превью.
  - `GenerateChamfer` (`geom == 4`, одна кромка): добавлены касательные дуги 90° / прямой подвод / без подвода; сырые `G00 Z`/`G01 Z` заменены на `EmitRapidZ`/`EmitCutZ`.
  - `GenerateChamfer` (`geom == 2/3` отверстие/бобышка): `useG02` передаётся и в дуги подвода/отхода, и в перекрытие.
  - `GenerateFaceMill`: разблокированы `cbLeadType` и `tbLeadSize`; добавлены касательные дуги 90° на вход/выход, 180° полукруглые переходы между строками (в режиме дуги), прямой подвод и спираль с `useG02`.
  - `GenerateRectPocket` и `GenerateHelicalBore`: разблокирован `cbLeadType` для кармана (применяется на чистовом проходе по стенке), добавлен спиральный вход кармана (`entryZ == 2`) и передача `useG02` в дуги расточки.
- **Определение геометрии детали по углам (`ScanForm`):**
  - Добавлена кнопка **`По углам`** с диалогом задания прямоугольника/кармана по 2 противоположным углам (оси X/Y) или по 3–4 углам с расчётом угла поворота `AngleDeg`. Поддерживается взятие текущих координат `XYZ` от щупа, отрисовка повёрнутого прямоугольника на 2D/3D холсте и передача в `MillForm`.
- **Журнал замеров и смещений (`MainForm`):**
  - Добавлены `ProbeHistoryEntry`, хранение до 20 последних событий (завершение `ActiveAction.Probe`, ручное обнуление осей / `SetWorkZeroAt`) с дельтами `ΔX, ΔY, ΔZ` по машинным координатам.
  - Кнопка **`Журнал (0)`** в нижней полосе шапки открывает тёмное окно с таблицей, кнопками `Копировать` и `Очистить`.
- **Полировка `ScanForm`:** добавлено авторастягивание последней колонки `lvPoints` (`ResizeLvPointsLastColumn`) при инициализации, ресайзе и перетаскивании сплиттера.
- **Самотест `--selftest-ui`:** расширен проверкой, что `cbLeadType` (`0/1/2`) и `chkUseG02G03` реально меняют G-код во всех 4 операциях (включая Фаску: прямоугольник, отверстие, кромка).

## v5.1.0 — 2026-12-20
- **Наведение порядка в корне проекта:** удалены устаревший архив `ncstidio.7z` и дублирующиеся черновики `Центр заготовки.txt`, `Центр отверстия.nc` (актуальные аналоги в `probe_macros/`); сохранены `NcStudio_Probe_Generator.hta`, `NcStudio_Probe_Generator.html`, `probe_macros/` и ярлык `NcStudio.exe — ярлык.lnk`. Обновлён `Запустить_Генератор.cmd` (по умолчанию запускает `.exe`, при отсутствии/ошибке — запасной `.hta`). В `.gitignore` добавлен шаблон `*.lnk`.
- **Устранение дублирования в `src/ProbeGenerator.cs`:**
  - Введена константа `MainForm.APP_VERSION = "5.1.0"` для заголовка окна.
  - Объединён запуск G-кода через DLL-мост в общий хелпер `RunGCodeViaBridge` / `RunMillGCodeViaBridge` (`PING`, экранирование, проверка 480 КБ с fallback в файл, `RUN`, отслеживание `ActiveAction`).
  - Экстренная остановка объединена в `public void TriggerEmergencyStopAll()`; убраны дублирующие кнопки `СТОП` на Tab 1 и Tab 3 (шапочный `■ СТОП` всегда видим); кнопки отмены на Tab 2 завязаны через `TriggerEmergencyStopAll()`.
  - Объединено сохранение `.nc` в `SaveGCodeToFile(...)` с транслитерацией кириллицы (`TransliterateCyrillicToAscii`), чтобы русские комментарии не превращались молча в `????`.
- **Полировка UI:**
  - `MillForm`: `chkUseG02G03` заменён на пару `CheckBox` (`18×18`, без текста) + кликабельный `Label lblUseG02G03` с контрастным цветом (`#94ACCC` в отключённом состоянии) для читаемости «G02/G03 (только круги)».
  - `ScanForm`: включён `OwnerDraw = true` на `lvPoints` в тёмной теме (`#2A303C` заголовок, сетка `#262C3A`, выделение `#254D7E`).
  - Мини-режим: убрана дублирующая кнопка `Развернуть настройки и код` (оставлена одна `Полн.` в шапке).
- **Новые UX-улучшения:**
  - Сохранение и восстановление всех настроек `MillForm` (операция, геометрия, инструмент, S/F, Z, заход/подвод, `G02/G03`) в `probe_settings.ini`.
  - `ScanForm`: добавлена компактная кнопка `Копир.` для копирования сводки КИМ (`SummaryText()`) в буфер обмена.
  - `--selftest-ui`: расширен автоматическим smoke-тестом экспортов CSV, XYZ и DXF во временную папку с проверкой валидности и удалением временной папки.

## v5.0.2 — 2026-12-20
- Исправлен зависающий статус `► Переезд в X0 Y0...` и `► Фрезеровка запущена (DLL)...`: добавлен учёт активного действия (`ActiveAction`: `Probe`/`QuickMove`/`Mill` + `actionStartedAt`) с автосбросом при `idle` в `StartBridgePollAsync()` и остановкой по `Escape` для любого активного действия.
- Исправлена поломка шапки и DRO при выходе из мини-режима (`ApplyHeaderPillsLayout(bool mini)` восстанавливает все 5 кнопок, ширину `pnlRightPills`, видимость индикаторов вкладок и `tlpDro`/`lblDroOffline`), а также возвращён `MinimumSize = 980×600`.
- Улучшена читаемость и понятность `chkUseG02G03` в `MillForm`: динамический текст (`G02/G03 I/J` / `G02/G03 (только круги)`), контрастный цвет и подсказка.
- Устранены обрезки текста на `1180×750`: расширены кнопки шапки (`25%`/`50%`/`100%`, `В X0Y0`, `■ СТОП`, `Мини`, `Поверх`), сокращена подпись `Перекос Y+ (шаг X)` / `Перекос X+ (шаг Y)`, расширена `Авто 4т.`, перекомпонованы поля сетки Z (`Безопасн. Z (+мм)`) и нижняя панель `ScanForm` (`Экспорт DXF`).
- Безопасность `MillForm`: блокировка `BtnMillRunDll_Click` при наличии `' ERROR:` в G-коде; при `ERR TOO_LARGE` добавлено подтверждение открытия файла вместо автооткрытия; унифицирован порядок пунктов `cbFaceOrigin` (`0` = Центр, `1` = Угол).
- Мелкие исправления: `SanitizeFileName` (`.nc` по умолчанию и защита `CON`/`PRN`/`AUX`/`NUL`/`COM1..9`/`LPT1..9`), очистка `\r`/`\n` в CSV, замыкание контура `f.Kind == 3` в DXF, удаление мёртвого `lblLive` в `ScanForm`.
- `NcProbeBridge.cpp` / `NcProbeBridge.dll` (x86, `WINDOWS,5.01`): исправлена сигнатура `FnStop` (`void`), увеличен буфер UTF-8 в `SehGetAlarmUtf8` (`1024`), `DecodeEscaped` теперь возвращает ошибку `ERR TOO_LARGE` вместо тихой обрезки.

## v5.0.1 — 2026-12-20
- Исправлено обнуление рабочих осей X / Y / Z кнопками `0` в шапке (`ZeroCurrentAxis` теперь передаёт в `CNcKernel::SetWorkcoor` целевой ноль `0.0000` и мгновенно синхронизирует `STATE`); добавлен быстрый сброс `X0 Y0` по клику на индикатор `G54..G59`.
- Устранён сбой `System.InvalidOperationException` (`SplitterDistance` / `Panel2MinSize`) при открытии вкладок «2. КИМ / Обмер» и «3. Фрезеровка».
- Обеспечена полная совместимость с Windows 7 SP1: заменены отсутствующие в шрифте `Segoe UI v5.01` Unicode-символы, адаптирован минимальный размер окна (`980×600`) под мониторы `1024×768`, `NcProbeBridge.dll` пересобрана с подсистемой `WINDOWS,5.01`.
- Добавлен автоматический UI-самотест (`--selftest-ui`) переключения всех вкладок, операций, мини-режима и ресайза.

## v5.0.0 — 2026-12-20
- **Полная перестройка верхней консоли ЧПУ, прямая телеметрия ядра `NcCore.dll` (`STATE`), адаптивная вёрстка `SplitContainer` и новая операция №4 «Выборка кармана (Pocket)»:**
  - **`NcProbeBridge.cpp` / `NcProbeBridge.dll` (пересобрана x86, проверена вживую на NcStudio 5.5.60):**
    - Добавлена команда **`STATE`** — прямое чтение из ядра `CNcKernel` за один вызов: `IDLE`, `PARSE`, `MS`, `SIMU`, `SIMVER`, `WCS (G54..G59)`, 64-битные рабочие и машинные координаты (`WX/WY/WZ/MX/MY/MZ`), живая подача `FEED` в мм/мин (подтверждено `600.0` на `G01 F600`), биты входов/полярности (`INRAW`, `POL`), выходов (`OUT` — бит 24 шпинделя) и `REF`.
    - Добавлены команды оперативного управления: **`PAUSE`**, **`RESUME`**, **`FEEDOVR <5..150>`**.
  - **`MainForm` (новая двухрядная консоль ЧПУ без наложений):**
    - **Тихое автоподключение `NcProbeBridge.dll`** при обнаружении запущенной `NcStudio.exe` (один раз на новый `PID`).
    - Прямое чтение DRO из ядра `STATE` каждые `100 мс` (работает даже при свёрнутой NcStudio!).
    - **Живой индикатор датчика щупа `btnProbeLed`** (`● ЩУП: СВОБ.` / `● ЩУП: КАСАНИЕ!`) по `(INRAW ^ POL) >> port`, с кликом-импульсом в симуляторе.
    - Бейдж активной СК (**`G54..G59`**) и кнопки быстрого обнуления **`0`** по каждой оси `X / Y / Z` (с `Shift+клик` без вопроса).
    - Нижняя панель оперативного управления: индикатор шпинделя (`S: ВЫКЛ` / `● S: ВКЛ!`), живая подача `F`, **`⏸`**, **`▶`**, **`25% / 50% / 100%`**, **`⌂ X0Y0`** и **`■ СТОП`**.
    - В мини-режиме видны и статус DLL, и живой индикатор щупа `btnProbeLed`.
  - **`MillForm` (полный редизайн + новая операция №4):**
    - Полностью устранён баг наезда `chkMill3D` на `lblCodeStats` (из скриншота): правая область переведена на горизонтальный **`SplitContainer`** с отдельным заголовком траектории (`1:1` + `chkMill3D`), адаптивной панелью кнопок (`TableLayoutPanel` из 5 колонок) и отдельной строкой статуса/статистики (`стр. | КБ | мм | ~время`).
    - Динамическая переупаковка контролов в `pnlOpChamfer` (убраны пустые дыры, расширен `clbCmmTargets` до 96 px), динамические подписи привязки, умный `.Enabled` для полей в `gbEntry`, `ToolTip` и предупреждения перед запуском при **`S = 0`** или **`reqRadius > maxRadius`**.
    - **Новая операция №4: `Выборка прямоуг. кармана (Pocket)`** — выборка концентрическими кольцами от центра наружу с вертикальным/рамповым врезанием, попутным/встречным направлением и чистовым обходом стенки (припуск `0.15 мм`), плюс поддержка 4-точечного замера щупом.
    - В 3D-превью добавлена триада осей `X/Y/Z` и отметка `(Z×1.5)`.
  - **`ScanForm` (адаптивная вёрстка):**
    - Переведена на вертикальный **`SplitContainer`** с `Dock`-вёрсткой заголовка визуализации (`cbViewMode` + `chkZExag` + `1:1`), `lvPoints` и нижней панели кнопок.

## v4.5.0 — 2026-12-20
- **Глубокий аудит кода, потокобезопасности, математики траекторий и доработка UI/UX:**
  - **`NcProbeBridge.cpp` / `NcProbeBridge.dll` (пересобрана x86):**
    - Устранена race condition при выгрузке DLL (удалён `DeleteCriticalSection(&g_SimLock)` из `DLL_PROCESS_DETACH`).
    - Исправлен `LeaveCriticalSection` в `__except` через флаг `locked`.
    - Буфер команд и G-кода увеличен с 64 КБ до **512 КБ** (`ERR TOO_LARGE` вместо молчаливой обрезки).
  - **`MainForm` (3D-Щуп):**
    - Убраны фризы UI-потока: опрос DLL (`PING` / `ALARM`) переведён в `ThreadPool` с `SafeBeginInvoke`; поиск процесса `NcStudio` троттлится (1 раз в 1.25 с) с `Process.Dispose()`.
    - `TryReadCtrlDouble` исключает ложные `0,0,0` при чтении координат (безопасный `SETWORK`).
    - Исправлены ID наружных углов (`oc_xm_yp`..`oc_xp_ym`), убрана перезапись скрытых полей `in_xy`, добавлена защита от деления на 0 в `circ_3pt_*` и учёт `chkNoZero` в `edge_*`.
    - `ParseD`/`ParsePosD`/`ParsePort` фильтруют `NaN`/`Infinity` и отрицательные значения с подсветкой невалидных полей; унифицирован дефолт `tbSlow = 25`.
    - `BtnBridgeConnect_Click` переведён на `LoadLibraryW` + `Encoding.Unicode` и проверку `WaitForSingleObject` перед `VirtualFreeEx`.
    - `SaveSettings()` вызывается при закрытии, сохраняются `currentMode` и `tbFileName` (с санитизацией пути); `LoadSettings()` использует `suppressParamUpdate`.
    - Устранены утечки GDI+ (`PicDiagram_Paint`, кэш шрифтов `SelectMode`, `using` в `BtnCalib_Click`) и таймера `droTimer`.
    - UI/UX: исправлены высоты панелей и `settingsFlow`, переработан мини-режим (`СТОП` закреплён внизу без скролла, статус DLL виден, возврат восстанавливает вкладку и `TopMost`), индикация `Z→XY` на диаграмме при `chkProbeZFirst`, `ToolTip` и горячая клавиша `F12` для экстренного `СТОП`.
  - **`ScanForm` (КИМ / 3D-Обмер):**
    - `FitCircle2D` защищён от вырожденного `det` и `NaN`/`Infinity`/аномальных диаметров; `Kind == 1` фильтрует `Z-`; `SummaryText()` вычисляет реальный `minD..maxD`.
    - Устранены дублирование/обнуление фич `3D-Щуп`, лишние вызовы `UpdateLastScanData` и паразитный таймер `uiTimer`.
    - Все фоновые потоки используют `SafeBeginInvoke` и потокобезопасный снимок `MainForm.ProbeParams`.
    - Исправлены: перечитывание `startX/Y/Z` в `Авто 4т.`, инкремент `done` в `Сетке Z`, шаг `0.2 мм`, асинхронный `STOP`, блокировка кнопок во время сканирования.
    - Экспорт CSV/XYZ/DXF обёрнут в `using` + `try/catch`; в DXF добавлены `$ACADVER AC1009`, `$INSUNITS 4` и экспорт контуров `Kind == 3`.
    - UI/UX: подсветка выделенных точек в 2D/3D, фильтр тепловой карты по `Z-` с `LinearGradientBrush`, 3D-триада осей, кнопка сброса `1:1`, подтверждения на удаление/очистку и клавиша `Delete`.
  - **`MillForm` (Фрезеровка):**
    - Исправлены знаки дуг подвода/отхода в `GenerateChamfer` и `GenerateHelicalBore` (устранён разворот на 180°) и fallback при малом `rPath` в расточке.
    - `ExecuteClosedPolyWithStrategy`: дорез первого сегмента `p0→p1` на полной глубине после рампы и ограничение `leadSize` для карманов.
    - `GenerateFaceMill`: подъём на `safeZ` между Z-проходами и проверка `overX < toolD`.
    - `GenerateChamfer` (мульти-фаска из КИМ): `localSafeZ` по высоте элемента и поддержка контуров `Kind == 3`; `EmitRapidZ`/`EmitCutZ` для синхронного 3D-превью.
    - Внутренний замер щупом больше не затирает `tbBaseZ` глубиной погружения и центрируется по X перед касанием Y; `btnStopDll` ставит `millStopRequested = true` и шлёт `STOP` асинхронно.
    - Проверка размера G-кода перед `RUN` (авто-fallback в файл при `> 480 КБ` / `ERR TOO_LARGE`).
    - UI/UX: debounce `120 мс` при вводе параметров, строка статистики G-кода (`стр. | КБ | Рез мм | ⚠ S=0`), панорамирование ЛКМ в 2D, компактная панель кнопок действий.

## v4.4.0 — 2026-12-20
- **Зум колесом мыши, панорамирование ПКМ и сброс двойным кликом в КИМ и Фрезеровке:**
  - В `pnlScanPlot` (2D чертёж, 3D сборка, карта Z) и `pnlToolpath` (2D и 3D траектория):
    - **Колесо мыши** — плавный зум (`0.2× .. 25×`) вокруг центра экрана.
    - **ПКМ (или колёсико)** — сдвиг (панорамирование) чертежа.
    - **ЛКМ в 3D** — вращение.
    - **Двойной клик** — сброс зума, сдвига и углов обзора.

## v4.3.2 — 2026-12-20
- **Живой аудит диалекта G-кода NcStudio 5.5.60 и устранение узких мест:**
  - Проверены вживую на NcStudio 5.5.60: `IF(0) ...;`, `G02/G03 I/J` (полный круг и винтовая спираль `Z`), выражения со скобками `X=-(#8+1)`, `M3 S12000 / G04 / M5` — все проходят с `OK | ALARM=OK NONE`. Кириллицы в генерируемом G-коде нет.
  - В `GenerateCode` добавлен гарантированный возврат **`G90`** перед `M801 / M30` — ни один режим щупа не оставляет NcStudio в относительном `G91`.
  - В `SaveSettings` / `LoadSettings` добавлено сохранение флагов **`double`** (Двойное касание) и **`nozero`** (Не обнулять).
  - В `PicDiagram_Paint` устранена утечка GDI+ хэндлов (`using` для `Pen`/`Brush`).

## v4.3.1 — 2026-12-20
- **Убрано мерцание надписей фазы (`переезд` ↔ `быстрый поиск`) в полосе активности `3D-Щуп`:**
  - Окно расчёта скорости по DRO увеличено с `40 мс` до **`300 мс`** (раньше UI-окно NcStudio обновлялось рывками, давая ложные скачки расчётной скорости).
  - Добавлены округление скорости до `5 мм/мин` и обновление строки только при реальном изменении текста.

## v4.3.0 — 2026-12-19
- **Живая телеметрия движения в полосе активности `3D-Щуп` (под координатами DRO):**
  - Вместо сухого «запущен поиск» в реальном времени (по машинным координатам `mx, my, mz`) отображается направление (`X+ / X- / Y+ / Y- / Z+ / Z-`), фаза (**`переезд`**, **`быстрый поиск`**, **`чистовое касание`**) и примерная скорость (`мм/мин`).
- **Объединение дублирующих кнопок «Замер» с поиском центров:**
  - Убраны отдельные дублирующие кнопки `Замер диаметра / паза X` и `Y` (`meas_x / meas_y`).
  - Теперь при завершении **`in_x` / `in_y` / `in_xy`** программа сама рассчитывает реальный размер отверстия/паза (с учётом диаметра шарика `D`) по машинному диапазону движения и сразу выводит его в полосе статуса: например, **`● Готово (центр X0 Y0): X = 40.000 мм, Y = 40.000 мм`**.

## v4.2.0 — 2026-12-19
- **Глубокий аудит и исправление критичных багов во всём проекте:**
  - **`ExecuteClosedPolyWithStrategy`:**
    - При смене направления обхода (`poly.Reverse(1, poly.Count - 1)`) стартовая точка `poly[0]` (середина стенки кармана) больше **не перепрыгивает обратно в угол**.
    - Добавлен флаг `isInternal`: нормаль захода/отхода теперь **всегда направлена внутрь** для кармана и **наружу** для наружной детали при любом фрезеровании (попутное / встречное).
    - Убран ранний `return;` в ветке рампы (`entryZ == 1`) — теперь после рампы всегда выполняются `overlap` и безопасный отход от стенки.
  - **Сквозная 3D-геометрия:** добавлены `EmitRapidZ` / `EmitCutZ` и параметр `zLevel` в `EmitPartCirclePreview` — круги и переходы рисуются на своих реальных высотах `Z`.
  - **Мгновенная синхронизация КИМ → Фрезеровка:** `main.UpdateLastScanData(points, features)` вызывается внутри `ScanForm.RefreshAllFeaturesAndUI()` при любом изменении точек.
  - **Глобальная строка статуса для сетки Z в КИМ:** показывает `▶ КИМ: Сетка Z i/N` в шапке под DRO.

## v4.1.1 — 2026-12-19
- **Исправлены все типы заходов (`Вертикально` / `Рампа` / `Спираль` и `Дуга` / `Прямая` / `Без`) в Торцовке и Расточке отверстий:**
  - **`GenerateFaceMill`:** убрано ограничение `overX >= 3.0`, из-за которого рампа и спираль не работали при `Вылет X = 0`. Теперь работают все 3 режима входа (включая наклонную рампу и винтовую спираль строго внутри кармана) + полная прорисовка `safeZ → appZ → рез → safeZ` в 3D.
  - **`GenerateHelicalBore`:** поддержаны все 3 режима `cbEntryZ` (`Вертикально по слоям`, `Рампа` с ограничением шага по углу `rampDeg`, `Спираль`) и все 3 режима `cbLeadType` (`Дуга`, `Прямая`, `Без`) + полная связная 3D-траектория.

## v4.1.0 — 2026-12-19
- **Глобальная полоса состояния операции прямо под координатами DRO (видна на всех 3 вкладках):**
  - В `headerBar` добавлена `pnlActivityStrip` с `lblLiveActivity` (`SetLiveActivity`): в реальном времени показывает, что сейчас делает станок (`▶ 3D-Щуп: поиск...`, `▶ КИМ: ПОИСК X+`, `▶ КИМ: переезд G01`, `▶ Фрезеровка запущена`, `■ СТОП`, `● Готов`).
- **Выбор элементов КИМ галочками + видимый 3D-заход в «Фаске 45°» (`Из КИМ (выбор элементов)`):**
  - Добавлен список с галочками **`clbCmmTargets`** и кнопка **`↻ Обновить список элементов из КИМ`** (по умолчанию отмечены внутренние отверстия, но можно отметить любой набор отверстий, карманов и наружных прямоугольников).
  - Для каждого отверстия добавлен **видимый в 3D заход и отход из центра** (`safeZ` перелёт → спуск → жёлтый заход из центра → бирюзовый рез → жёлтый отход к центру → подъём на `safeZ`).

## v4.0.0 — 2026-12-19
- **Честная торцовка (`GenerateFaceMill`) с учётом радиуса фрезы и вылетов `X` / `Y`:**
  - Добавлены поля **`Вылет X (0=внутри)`** и **`Вылет Y (0=внутри)`** (по умолчанию `0.0`).
  - При `0.0` край фрезы **строго не выходит** за габарит детали/кармана (`sxLeft = x0 + R`, `sxRight = x1 - R`, `syStart = y0 + R`, `syEnd = y1 - R`).
- **Безопасный заход NX CAM для внутреннего кармана:**
  - Траектория фаски внутреннего кармана теперь стартует из **середины прямой стенки** (не в углу!).
- **3D-карта траектории фрезы с вращением мышью (`ToolpathSeg` с `Z1/Z2` + `chkMill3D`):**
  - В правой панели «3. Фрезеровка» включён интерактивный 3D-вид (тяни мышью), показывающий высоту холостых переездов, жёлтую рампу/спираль захода, рез и точки замера.
- **Мульти-фаска всех отверстий из КИМ:**
  - Новый режим **`Все отверстия из КИМ (мульти-фаска)`** автоматически обходит и снимает фаску 45° со всех замеренных внутренних отверстий с безопасным подъёмом `safeZ`.
- **Подачи обмера и сквозная синхронизация размеров во «Фрезеровке»:**
  - В `gbSource` добавлены поля **`Fобм XY`** и **`Fобм Z`**.
  - После `⚡ Замерить щупом` полученные `X×Y` и `Ø` сразу синхронизируются во все операции (`tbChDimX/Y`, `tbFaceX/Y`, `tbBoreHoleD`).

## v3.5.0 — 2026-12-19
- **Авто-переезд в выбранный центр или угол + обнуление `G54` (`SETWORK`) после замера в «3. Фрезеровка»:**
  - `⚡ Замерить щупом` теперь строго следует выбранной привязке (`Центр детали` или `Левый нижний угол`): после касаний шпиндель переезжает именно в эту точку, автоматически обнуляет **`G54` (`X0 Y0 Z0`)** через `SETWORK` и выставляет базу `0.000, 0.000, 0.000` (не сбивая выбранный тип привязки).
- **Живые точки касаний на чертеже во вкладке «3. Фрезеровка»:**
  - Во время замера вместо старого заложенного квадрата/круга отображаются **реальные точки касаний `Z- / X- / X+ / Y- / Y+`** по мере срабатывания датчика (как в КИМ).
  - После завершения замера снятые точки остаются наложенными поверх траектории обработки для наглядного контроля.

## v3.4.2 — 2026-12-19
- **Исправлено поведение датчика, тайминги `G904` и добавлен аварийный `■ СТОП ЗАМЕРА` в «3. Фрезеровка»:**
  - Во время замера кнопка **`⚡ Замерить щупом`** превращается в активную красную **`■ СТОП ЗАМЕРА`** (с флагом `millStopRequested`): мгновенно останавливает станок (`STOP`) и обрывает все оставшиеся шаги.
  - Чётко разделены статусы переезда (`переезд (G01)...`, голубой — датчик не слушается) и поиска (`ПОИСК (жду датчик!)`, жёлтый — активен `G904`).
  - `BuildSingleTouchAxisCode` и `BuildSingleTouchZCode` теперь учитывают чекбокс **«Двойное касание» (`chkDouble`)**.
  - Пауза между импульсами `SIMPULSE` (`GetAutoSimGapMs`) теперь рассчитывается автоматически по реальному времени отъезда `tbRet` на подаче `tbZf` / `tbMove`, чтобы 2-й импульс авто-тыка не пропадал до старта 2-го `G904`.

## v3.4.1 — 2026-12-19
- **Полный наружный обмер (Z + 4 стенки X/Y) по кнопке `⚡ Замерить щупом` во вкладке «3. Фрезеровка»:**
  - Для **Прямоугольник (наруж.)**, **Бобышка круглая (наруж.)** и **Торцовка** кнопка теперь не останавливается на касании `Z-`, а выполняет полный 5-точечный цикл: верх `Z-`, перепрыгивание на ±X/±Y (текущий габарит + запас `10 мм`), касание всех 4 наружных стенок с учётом радиуса шарика, возврат в вычисленный центр и автозаполнение `X`, `Y`, `Z` и `Wx × Wy` (или `Ø`).

## v3.4.0 — 2026-12-19
- **Контекстная кнопка `⚡ Замерить щупом` во вкладке «3. Фрезеровка» (как в Haas IPS, без шумных списков):**
  - Полностью убран громоздкий выпадающий список источников из `gbSource`.
  - Вместо него — чистая полоса: **`⚡ Замерить щупом`** | **`G54 (0,0,0)`** | **`DRO`**, координаты `X/Y/Z` и строка подсказки/прогресса.
  - Кнопка сама понимает, что мерить под выбранную операцию и форму:
    - **Отверстие / Расточка** → 4 касания внутри (`X- / X+ / Y- / Y+`) с учётом радиуса шарика → сразу подставляет центр `X/Y`, `Z` и реальный `Ø`.
    - **Внутренний карман** → 4 касания внутри → сразу подставляет центр `X/Y`, `Z` и реальные `X×Y`.
    - **Торцовка / Наружная геометрия** → касание `Z-` → сразу подставляет `Z` верха детали.
  - Поддерживает `Авто-тык (симул.)` в симуляторе NcStudio.

## v3.3.0 — 2026-12-19
- **Редизайн блока «База и Teach-In» во вкладке «3. Фрезеровка» (по стандарту Siemens ShopMill / Fanuc Manual Guide i):**
  - Операция фрезеровки перенесена наверх — пользователь сначала выбирает **что** фрезеровать, а ниже явно заполняет базу и размеры.
  - Убрана вся скрытая магия автоперезаписи: выбор пункта в списке замеров или смена операции/геометрии больше **не перезаписывают** введённые поля втихую.
  - Добавлена панель явных кнопок: **`G54 (0,0,0)`**, **`Взять DRO`**, **`Подставить`** (подставляет `X/Y/Z` и размеры из выбранного замера `[КИМ]` / `[3D-Щуп]` строго в текущую операцию и геометрию) и **`↻`**.
  - При явном переходе из КИМ / 3D-Щуп (`LoadFeatureFromScan`) геометрия и размеры по-прежнему выставляются автоматически (`allowSwitchGeometry = true`).

## v3.2.2 — 2026-12-19
- **`MillForm.LoadContourFromScan`:** автоматически выбирает последний валидный контур (`Kind == 3`) и проставляет его `selectedContourFeatureId`, чтобы не подмешивались точки от других элементов КИМ.
- **Защита щупа в `Авто 4т.` (`ScanForm`):** блокирует запуск внутреннего 4-точечного цикла, если активный элемент наружный (`!feat.IsInternal`).

## v3.2.1 — 2026-12-19
- **Исправлены 5 багов аудита связи «3D-Щуп / КИМ / Фрезеровка»:**
  - `MainForm.UpdateLastScanData` больше не стирает сохранённые элементы `[3D-Щуп]` при добавлении точек в КИМ.
  - В `RecordProbeFeatureFromCurrentMode` для внутренних режимов (`in_xy / in_x / in_y`), где поля `Wx/Wy` скрыты, передаётся только база центра (`Kind = 2`, без скрытых старых размеров).
  - `MillForm.RefreshSourcesQuiet` сохраняет выбор **`Вручную (свои X / Y / Z)`** (после кнопки `DRO`) при переключении вкладок — больше не сбрасывается на `G54`.
  - В `MillForm.cbOp.SelectedIndexChanged` при смене операции (`Фаска` ↔ `Торцовка` ↔ `Расточка`) размеры автоматически подтягиваются из выбранного замера `[КИМ]` / `[3D-Щуп]`.
  - В `ScanForm.BtnAuto4Touch_Click` исправлена опечатка `«Podkl. DLL»` → `«Подкл. DLL»` и заменён жёсткий возврат `F600` на скорость `GetXYMoveFeed()`.

## v3.2.0 — 2026-12-19
- **Исправлена видимость кнопки `Авто 4т.` в «2. КИМ / 3D-Обмер» (`ScanForm`):**
  - `btnAuto4` добавлена в `gbMan.Controls` и в `SetCompassEnabled` (ранее кнопка создавалась, но не добавлялась на форму).
- **Переделана связь «3D-Щуп / КИМ → Фрезеровка» (по схеме ShopMill / PathPilot):**
  - Разделены **база нуля** и **геометрия операции**: в выпадающем списке источника теперь пункт `0` = **`Ноль детали (G54: X0 Y0 Z0) — от 3D-Щупа`** (ставит `0, 0, 0` и не сбивает выбранную форму и размеры), пункт `1` = **`Вручную (свои X / Y / Z)`** (сюда переключает кнопка **`DRO`**), далее реальные замеры `[КИМ]` и `[3D-Щуп]`.
  - В `RecordProbeFeatureFromCurrentMode` для `in_xy` / `out_xy` всегда заполняются полные размеры `WidthX`, `WidthY` и `Diameter`.
  - При смене геометрии в «Фаске 45°» (`cbChGeom`: прямоугольник ↔ отверстие/бобышка) оба размера `X` и `Y` (или `Ø`) синхронно подтягиваются из выбранного замера, а для `G54` / `Вручную` введённые значения не перезаписываются.
  - Для элементов `[3D-Щуп]` выбор источника больше не перебрасывает принудительно `Торцовку` или `Расточку` на `Фаску 45°`.

## v3.1.0 — 2026-12-19
- **Сквозная передача замеров из «1. 3D-Щуп» в «3. Фрезеровка» (все формы):**
  - Добавлен тег источника `SourceTag` (`[КИМ]` / `[3D-Щуп]`) в `MeasuredFeature`.
  - После `▶ Пуск (DLL)` или по новой кнопке **`→ Фрез.`** в правой панели `3D-Щуп` создаётся/обновляется элемент с реальной формой: отверстия (`Ø`), валы/бобышки (`Ø`), внутренние карманы и наружные заготовки (`Wx × Wy`), наружные углы (`oc_fl/fr/bl/br` с точным расчётом центра от угла) и плоскости Z.
  - Список источников во вкладке **«3. Фрезеровка»** теперь обновляется автоматически при переключении на вкладку (`RefreshSourcesQuiet`).
- **Кнопка `DRO` во вкладке «3. Фрезеровка»:**
  - В блоке источника добавлена кнопка **`DRO`** для мгновенного захвата живых координат `X/Y/Z` с табло NcStudio в базу обработки.
- **Авто-обмер 4 точек (`Авто 4т.`) в «2. КИМ / 3D-Обмер»:**
  - Добавлена кнопка **`Авто 4т.`** рядом с компасом — автоматически делает 4 касания `X- / X+ / Y- / Y+` с возвратом в стартовую точку и записывает реальные размеры и центр (работает как для окружностей `Ø`, так и для прямоугольников/карманов `Wx × Wy`).

## v3.0.2 — 2026-12-19
- **Исправлено 3D-построение диаметров по уровням Z в КИМ (`ScanForm`):**
  - Добавлена структура срезов `CircleSlice` и кластеризация XY-точек окружности/цилиндра по уровням `Z` (допуск `0.5 мм`) в `MeasuredFeature.Recalculate`.
  - В `FitCircle2D` добавлен fallback для коллинеарных точек (поиск самой удалённой пары) — теперь 2 точки внизу и 2 точки сверху на одной линии `Y = const` не ломают расчёт (`det == 0`).
  - В 3D-виде (`PnlScanPlot_Paint`) убран выдуманный цилиндр для одного уровня Z: одиночный срез рисуется честным кольцом с подписью `Ø... Z...`; 2+ среза соединяются в реальный конус/ступенчатую втулку; соосные срезы из **разных** элементов на разных Z связываются пунктирными рёбрами.
  - В 2D-чертеже и экспорте DXF отображаются/выгружаются все срезы `CircleSlice` с их реальными Z и диаметрами.

## v3.0.1 — 2026-12-19
- **Убран дубль панели симуляции во вкладке «КИМ / 3D-Обмер»:**
  - Удалена дублирующая полоса `ДЕМО-ЩУП (симуляция)` внутри `ScanForm` — теперь симуляция щупа находится только в единой сворачиваемой нижней панели `SIM` главного окна.
  - Чекбокс **«Авто-тык (симул.)»** перенесён в единую нижнюю панель `simBar` главного окна (рядом с кнопкой `Сброс`).
  - Таблица замеров `lvPoints` во вкладке КИМ поднята выше и увеличена по высоте (с `295` до `326 px`).

## v3.0.0 — 2026-12-19
- **Исправлена ошибка «Запрещённый режим NcStudio» (`MS=0301`) при запуске через DLL:**
  - В `NcProbeBridge.dll` (`src/NcProbeBridge.cpp`) подключён `CNcKernel::SetModestate_Mode`. Если ядро находится в режиме `0x0300` (BKREF/запрещённый режим), перед `RunGCode` мост автоматически переключает режим в `0x0200` (Auto), ждёт `80 мс` и запускает задачу.
- **Полный редизайн UI/UX — единое окно Industrial Dark CNC:**
  - Все 3 рабочих пространства (**`1. 3D-Щуп`**, **`2. КИМ / 3D-Обмер`**, **`3. Фрезеровка`**) объединены в **одно окно** со встроенными вкладками — больше никаких перекрывающихся окон.
  - Новая верхняя шапка с **цифровым 3-осевым табло DRO** (`X` красный / `Y` зелёный / `Z` синий, `50 мс`, видно на всех вкладках), кнопкой-пилюлей **`● DLL: Своб. / Подкл. DLL`**, переключателем **`SIM`**, **`Мини`** и **`Поверх`**.
  - Нижняя полоса демо-щупа (`SIM`) теперь сворачиваемая (по умолчанию скрыта, чтобы не загромождать экран в цеху) и **автоматически раскрывается при появлении аварии `ALARM`**.
  - Правая панель «3D-Щуп» перекомпонована: крупная кнопка **`Открыть в NcStudio`**, рядом **`▶ Пуск (DLL)`** и **`■ СТОП`**, компактная строка файла (`Сохранить` / `Копировать`) и увеличенное поле G-кода.

## v2.2.4 — 2026-12-19
- Пересобрана `NcProbeBridge.dll` (`x86 /MT`, `140 288` байт) с проверками `IsParseEngineIdle` / `GetModestate`, ожиданием до `400 мс` перед `RunGCode` и диагностикой `MS=%04X PARSE=%d`.

## v2.2.3 — 2026-12-18
- **Диагностика и исправление `ERR RUN_FAIL (0)`:** по дизассемблеру `NcCore.dll::CNcKernel::RunGCode` (`0x100071F0`) установлено, что `false (0)` возвращается в 3 случаях: станок не в состоянии Idle (`state != 1`), парсер G-кода ещё занят (`IsParseEngineIdle() == false`) или запрещённый режим (`modestate & 0xFF00 == 0x300`).
- В `src/NcProbeBridge.cpp` добавлены проверки `IsParseEngineIdle` и `GetModestate`, ожидание освобождения до `400 мс` перед `RunGCode` и возврат `MS=%04X PARSE=%d` в `PING` / ошибках `RUN` (сама `NcProbeBridge.dll` сейчас занята запущенной `NcStudio.exe`, пересоберётся после её закрытия).
- В `src/ProbeGenerator.cs` добавлена расшифровка `ExplainRunError` на русский язык и авто-повторы при `ERR BUSY` / `PARSE=0` / `RUN_FAIL (0)` в `ScanForm.RunAndWaitIdle`. Пересобран `NcStudio_Probe_Generator.exe` (`x86`, `163 840` байт).

## v2.2.2 — 2026-12-18
- Пересобрана `NcProbeBridge.dll` (`x86 /MT`, `139 776` байт) с переиспользованием канала Named Pipe (`hPipe`) из v2.2.1 (устраняет гонку подключений на стороне DLL).
- Проверено сквозное соблюдение настройки полярности сигнала (`cbPol`: `Касание=1/Отпуск=0` или `Касание=0/Отпуск=1`) во всех путях: генератор G-кода, `BuildSingleTouchAxisCode`, `BuildSingleTouchZCode`, демо-кнопки (`Тык`, `2-ступ.`, `Зажать`, `Залип`) и `Авто-тык` в `ScanForm`.

## v2.2.1 — 2026-12-18
- **Исправлена гонка Named Pipe (причина срывов авто-сетки и компаса):**
  - В `MainForm.SendPipeCmd` добавлена потокобезопасная блокировка `lock (pipeLock)` и до 6 повторных попыток подключения (`35 мс` пауза) — запросы `PING`/`ALARM` из таймера DRO больше не мешают командам `ScanForm`.
  - В `src/NcProbeBridge.cpp` канал `hPipe` переиспользуется между запросами вместо закрытия/пересоздания на каждый вызов (пересоберётся в `NcProbeBridge.dll` после закрытия `NcStudio.exe`).
  - В `ScanForm.RunAndWaitIdle` добавлены до 6 повторов на `ERR BUSY`, паузы стабилизации (`250 мс` до опроса, `150 мс` после `IDLE=1`) и явный вывод текста ошибки в `lblDelta` / `lblProgress`.
- **Ручной переезд и стоп прямо на компасе `ScanForm`:**
  - Добавлена галочка **«Ручн. переезд, мм:»** (переключает стрелки компаса с поиска `G904` на безопасный шаговый переезд `G91 G01` без записи точки), кнопка **`⬆ Z+`** и красная кнопка **`СТОП`** для мгновенной остановки зависшего поиска.
- **Авто-тык для симуляции (`ScanForm`):**
  - На панели демо-щупа добавлена галочка **«Авто-тык (симул.)»**: в режиме симулятора NcStudio (`SIMVER=1`) автоматически подаёт 2-ступенчатый импульс `SIMPULSE` на каждый `G904` — проверено на живом прогоне сетки из 6 точек (`6/6 OK`).

## v2.2.0 — 2026-12-18
- **Обнуление `X0 Y0` прямо в центре замеренного элемента (`SetWorkcoor`):**
  - В `NcProbeBridge.dll` добавлена команда `SETWORK <mask> <x> <y> <z>` (мгновенно задаёт рабочую систему `G54` в `CNcKernel::SetWorkcoor`, без запуска `G92` и без движения станка).
  - В `ScanForm` добавлена кнопка **«0 в центр XY»** — переносит рабочий ноль NcStudio в вычисленный центр активного элемента и синхронно сдвигает все точки таблицы и 2D/3D чертежа.
- **Родные хуки ядра (`SetNcKernelHook` / `ReleaseNcKernelHook`):**
  - `NcProbeBridge.dll` подписывается на события ядра NcStudio; в `PING` возвращаются `HOOK`, `EVT`, `LAST`, `WCS`. В статусе моста отображается `, H` при активном хуке.
- **Перевод аварий портов без китайских кракозябр (`GetPortAlarmMessage`):**
  - В `NcProbeBridge.dll` добавлена команда `ALARM`, которая декодирует строку из `CP936` (GBK) в `UTF-8`.
  - В `MainForm` добавлен переводчик типовых аварий NcStudio (E-Stop, концевики, серво, шпиндель, прерывание) — текст показывается на нормальном русском языке в статусной строке.

## v2.1.0 — 2026-12-18
- **Демо-датчик для симуляции прямо в NcStudio (`SimulateInport`):**
  - В `NcProbeBridge.dll` (`src/NcProbeBridge.cpp`) подключён нативный вызов `CNcKernel::SimulateInport` из `NcCore.dll` с сохранением полярности остальных портов (`kernel + 0xAA0`), чтобы не задевать E-Stop/концевики. Добавлены команды Named Pipe: `SIMIO <port> <0|1>`, `SIMPULSE <port> <hit> <holdMs> <count> <gapMs>`, `SIMRESET`, `SIMOFF`; в `PING` добавлены флаги `SIMU`, `SIMVER`, `SIMIO`.
  - В главном окне (`MainForm`) добавлена панель **«ДЕМО-ЩУП (симуляция)»**: **«Тык (300 мс)»**, **«2-ступ. тык (G904)»** (быстрое касание → пауза 900 мс → чистовое), **«Зажать (удерж.)»**, переключатель **«Залип: ВЫКЛ / КАСАНИЕ!»** и **«Сброс»** (работает с учётом выбранной полярности `Hit=1/0` и номера порта `0–7`).
  - Компактная полоска демо-кнопок продублирована и в окне **«КИМ-обмер» (`ScanForm`)** над таблицей точек — удобно гонять компас-щуп и сетку Z на симуляторе без переключения окон.

## v2.0.0 — 2026-12-18
- **Полная совместимость G-кода с NcStudio 5.5.60:** из CAM-генератора убраны неподдерживаемые `%`, `G49`, `G80`, `G40` и комментарии `( ... )` — используется только `G90 G17`, комментарии `' ...`, а для дуг и спиралей по умолчанию применяется 72-сегментная 3D-интерполяция `G01` (работает при любых настройках `IJK`, при желании включается `G02/G03 I/J`).
- **Направленный компас-щуп и элементный КИМ-обмер (`ScanForm`):**
  - Вместо «слепого» ручного обмера добавлен **компас направлений (`↑ Y+`, `↓ Y-`, `← X-`, `→ X+`, `⬇ Z-`)** с автоподстановкой координат через DLL-мост, **автокомпенсацией радиуса шарика (`±D/2`)** и автоматическим отскоком от стенки.
  - Точки теперь группируются по **элементам детали** (*Окружность/Цилиндр*, *Прямоугольник/Кромки*, *Плоскость Z*, *Контур XY*) с МНК-расчётом центра, диаметра (по 2 и по 3+ точкам!), габаритов и погрешности.
  - **2D Чертёж и 3D Сборка детали:** объединяет все замеренные элементы на одной сцене (например, ступенчатая втулка из разных диаметров и высот Z рисуется целиком в 2D и 3D).
  - В **DXF-экспорте** кроме точек `POINT` сохраняются реальные `CIRCLE` и прямоугольники `LINE`.
- **Фрезеровка напрямую по замерам + стратегии захода (`MillForm`):**
  - Выбор любого замеренного элемента КИМ как источника координат (`Центр X`, `Центр Y`, `Z верха` и диаметр/размеры подставляются автоматически!).
  - Новая панель **«Заход инструмента, рампа и подвод»**: прямое врезание, наклонная 3D-рампа (`°`), спираль (Helix), подвод/отход **по касательной дуге (`R`)** или **по прямой (`L`)**, выбор попутного/встречного фрезерования (`Climb/Conventional`), отдельная подача захода и перебег на стыке.

## v1.7.0 — 2026-12-18
- **Плавная синхронизация DRO (50 мс):** интервал чтения рабочих координат из NcStudio уменьшен с `250 мс` до `50 мс` (~20 FPS, без нагрузки на DLL-мост — `PING` остался раз в секунду).
- **Живая 2D/3D визуализация в модуле «Обмер / Скан» (`ScanForm`):**
  - Встроенный график на базе GDI+ с тремя режимами: **Тепловая карта Z + 2D** (цветовая шкала и легенда `Zmin/Zmax/ΔZ`), **2D Контур XY (КИМ)** с габаритами детали и **интерактивная 3D-изометрия** (вращение мышью + галочка `Z x5`).
  - Кнопка **«В Фаску 45° ->»** передаёт обмеренный контур напрямую в генератор фаски.
- **Модуль «Быстрая фрезеровка» (Conversational CAM, `MillForm`):**
  - **Фаска 45°:** наружный и внутренний прямоугольник, круглое отверстие и бобышка, прямая кромка, а также **произвольный контур из точек «Обмера»** (с автоматическим расчётом заглубления `Z = -(C + extraZ)` и компенсацией притупления кончика + `extraZ`).
  - **Торцовка плоскости:** змейка с заданным перекрытием `% от D`, вылетом за край и разбивкой по глубине Z.
  - **Расточка отверстия по спирали:** непрерывная винтовая интерполяция `G03` с опцией чистового круга по дну (`spring pass`).
  - Живой предпросмотр траектории, сохранение в `.nc`, открытие в окне NcStudio (`ID_FILE_OPEN`) и запуск через DLL-мост.

## v1.6.0 — 2026-12-18
- **Сквозная синхронизация координат (живой DRO):** `NcStudio_Probe_Generator.exe` каждые `250 мс` читает текущие рабочие координаты `X, Y, Z` напрямую из окна `NcStudio 5.5.60` (`ID 11232/11233/11234`, без инжекта!) и отображает их в верхней панели.
- В диалоге **«Калибровка шарика»** появилась кнопка **«Взять |X| из NcStudio»** для автоподстановки замеренного диаметра.
- Добавлен полноценный модуль **«Обмер / Скан» (`ScanForm`)**:
  - **Ручной обмер (КИМ):** запись текущей точки `XYZ` в 1 клик, автоматическое касание `Z-` с записью точки (через DLL-мост), расчёт `ΔX, ΔY, ΔZ`, `2D` и `3D` расстояний между выбранными точками.
  - **Авто-сканирование сетки Z (DLL):** змейкой по `Размер X/Y`, `Шаг X/Y` и `Безопасная Z` с прогрессом и кнопкой `СТОП`.
  - **Экспорт результатов:** `CSV` (для Excel, UTF-8 BOM), `XYZ` (облако точек) и `DXF` (AutoCAD R12 3D `POINT` для Компас-3D / AutoCAD / ArtCAM / SolidWorks).

## v1.5.1 — 2026-12-18
- Исправлена кнопка **«Сохранить и открыть в NcStudio»**: убран тихий вызов `CNcKernel::LoadFile` (который загружал программу только в ядро в обход UI `CNcDoc`), теперь файл открывается через штатный диалог `ID_FILE_OPEN` (`0xE101`) с прямой подстановкой пути в контрол `Edit` окна `#32770` и нажатием `IDOK` — скрипт сразу виден в окне NcStudio.
- В `.exe`, `.html` и `.hta` скрываются все лишние неиспользуемые поля настроек для выбранного режима (например, скорости Z и диаметр шарика в тех режимах, где они не участвуют), а в генерируемом G-коде остаются только реально нужные переменные.
- Перегенерированы все 29 готовых `.nc` файлов в `probe_macros/` с очищенными шапками (без лишних переменных).

## v1.5.0 — 2026-12-18
- Добавлен 3D-поиск с осью Z (галочка «Сначала найти Z=0 (верх детали, затем XY)») для **наружных углов** (`oc_*`) и **краёв** (`edge_*`), а также готовый файл `27_Outer_Corner_3D_X-Y-Z.nc`.
- Добавлены 2 режима проверки ровности плоскости по Z: **«Перепад Z вдоль X (2 т.)»** (`28_Align_Z_Along_X.nc`) и **«Перепад Z вдоль Y (2 т.)»** (`29_Align_Z_Along_Y.nc`).
- Добавлены уведомления `M801` (`|M|Probe start...`, `|M|Probe OK`) и **защита от выхода за габарит** (`Макс. ход поиска`, по умолчанию `30 мм`): при превышении хода после касания срабатывает `M801 "|E|PROBE OUT OF RANGE!"` и авто-остановка `M00`.
- В `NcStudio_Probe_Generator.exe` добавлены режим **«Мини-панель» + «Поверх окон» (`TopMost`)** и нативный 32-битный **DLL-мост** (`src/NcProbeBridge.cpp` → `NcProbeBridge.dll`) для прямого вызова `LoadFile` / `RunGCode` / `Stop` через `NcCore.dll` (с автоматическим фоллбэком на `WM_COMMAND 0xE101`).

## v1.4.0 — 2026-12-18
- Добавлена полноценная поддержка оси **Z** (с бережными скоростями `80`/`15`/`10` мм/мин под ход щупа `1.5 мм`):
  - Новый режим **«Поверхность Z- (высота / Z0)»** (`25_Surface_Z_Minus.nc`) с поддержкой смещения подкладки и опции «Не обнулять координаты» для замера перепадов.
  - Чекбокс **«Сначала найти Z=0 (верх детали, затем XY)»** в режимах наружного центра и новый готовый файл `26_Outer_Center_Workpiece_XYZ.nc`.
- Переделаны настройки сигнала: вместо непонятных `NC/NO` добавлен явный выбор **«Касание=1, Отпуск=0 (Инверсия)»** (по умолчанию) и **«Касание=0, Отпуск=1 (Прямой NC)»**, а также поле **Порт входа (`0–7`)** для `I`/`J`/`K`.
- Перегенерированы все 26 готовых макросов в `probe_macros/` с инвертированной логикой сигнала (`P1/P0`, `Q1/Q0`, `H1/H0`).
- В `NcStudio_Probe_Generator.exe` кнопка «Сохранить и открыть в NcStudio» переведена на прямую отправку `WM_COMMAND 0xE101` (`ID_FILE_OPEN`) в MFC-окно `NcStudio` (не зависит от раскладки клавиатуры).

## v1.3.1 — 2026-12-17
- Подготовлен репозиторий для GitHub: добавлен `.gitignore` (исключены дистрибутив NcStudio, старые черновики и локальные файлы), расширен `README.md` с полным описанием всех 24 режимов, калибровки и сборки.

## v1.3.0 — 2026-12-17
- Добавлено 6 новых режимов пробинга (всего 24 режима в генераторе и в `probe_macros/`):
  - **Замер ширины / диаметра** внутри по X и Y (`19_Measure_Width_X.nc`, `20_Measure_Width_Y.nc`) — показывает реальный размер прямо на экране NcStudio с учётом диаметра шарика `D`.
  - **Поиск центра окружности по 3 точкам** (`21_Circle_3Pt_Y+.nc`, `22_Circle_3Pt_Y-.nc`) — точный расчёт центра по 3 осевым касаниям (`-X`, `+X`, `+Y`/`-Y`) для больших отверстий и дуг.
  - **Проверка перекоса кромки за 1 запуск** (`23_Align_Edge_Y+.nc`, `24_Align_Edge_X+.nc`) — 2 точки вдоль кромки с заданным шагом, на экране остаётся чистый перекос.
- Добавлен встроенный **калькулятор калибровки эффективного диаметра шарика** (`D_eff = D_old + D_real - D_meas`) в `.exe`, `.html` и `.hta`.
- В `NcStudio_Probe_Generator.exe` добавлена кнопка **«Сохранить и открыть в NcStudio»** (находит окно `NcStudio`, отправляет `Ctrl+O` и подставляет путь к `probe.nc` через буфер обмена, без автозапуска Старта).

## v1.2.0 — 2026-12-17
- Добавлен чекбокс «Не обнулять координаты (для выравнивания)» для всех 4 режимов поиска края (`X+`, `X-`, `Y+`, `Y-`) в `NcStudio_Probe_Generator.exe`, `.html` и `.hta` — позволяет измерять перекос заготовки/тисков без сброса `G92`.

## v1.1.0 — 2026-12-17
- Собран портативный `NcStudio_Probe_Generator.exe` (45 КБ, .NET 2.0/3.5 + `NcStudio_Probe_Generator.exe.config` для .NET 4.x) — работает на древней Windows 7 SP1 и Windows 10/11 без установки и без прав администратора, рисует схемы через GDI+, сохраняет настройки в `probe_settings.ini` и пишет `probe.nc` в 1 клик.
- Добавлен `Запустить_Генератор.cmd` для прямого запуска `NcStudio_Probe_Generator.hta` через `mshta.exe` (решает проблему отсутствия ассоциации `.hta` на Windows 11).
- В `NcStudio_Probe_Generator.html` / `.hta` добавлен HTML-фоллбэк схем без SVG для совместимости со старым IE8 на Windows 7.

## v1.0.0 — 2026-12-17
- Создан полный набор из 18 автономных 2D-макросов пробинга для NcStudio 5.5.60 (`probe_macros/`) без измерения высоты по Z: 4 края, 4 наружных угла, 4 внутренних угла, 3 внутренних центра (отверстие XY, паз X, паз Y), 3 наружных центра (заготовка XY, выступ X, выступ Y).
- Добавлен офлайн-генератор `NcStudio_Probe_Generator.html` (для любого браузера на Windows 7/10/11 без прав администратора) и оконная версия `NcStudio_Probe_Generator.hta` (с прямой записью в `probe.nc` в 1 клик).
- Во всех макросах реализованы: защита от включённого шпинделя (`#SSOUTPORT24`), управление буфером `M802 P196609`/`P196608`, 2-ступенчатое касание (быстрое + чистовое), компенсация диаметра шарика для краёв и углов, чистый ASCII без BOM.
