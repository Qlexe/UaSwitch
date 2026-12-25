# Власні можливості UaSwitch+

| Модуль | Статус | Точки інтеграції |
|---|---|---|
| Перевірка релізів власного форку | Реалізовано | src/Updater.cs, src/Custom/ForkInfo.cs |
| Відображення версії форку та базової версії | Реалізовано | src/SettingsForm.cs, fork/version.py |
| Синхронізація стабільних релізів | Конфігурація готова | fork/sync.sh, .github/workflows/fork-sync.yml |
| Збірка та підготовка портативних релізів | Конфігурація готова | fork/build.sh, .github/workflows/fork-release.yml |

| Раннє перемикання з 2–5 літер | Реалізовано | src/Custom/EarlyLayoutPolicy.cs, AutoDetector, KeyboardMonitor, Converter, SettingsForm, tests/custom/EarlyLayoutTests.cs |

Додавай нові можливості окремими рядками, вказуючи файли й тести.
