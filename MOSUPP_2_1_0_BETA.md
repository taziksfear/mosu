# Morasooma / MosuPp 2.1.0 beta

Закрытая сборка для локальной проверки Relax PP, основана на публичной ветке Morasooma. Формула соответствует тестовой 2.0.10 и встроена в клиент: импортировать .mosupp не нужно. Готовые сборки раздаются тестерам отдельно; этот патч не публикует релиз и не меняет сервер.

## Windows x64

1. Распакуйте весь ZIP в отдельную папку, не поверх установленного клиента.
2. Запустите Morasooma.exe из распакованной папки. Установка отдельного .NET не нужна. EXE не подписан.
3. Проверьте в настройках Relax PP, что выбран MosuPp 2.1.0 beta (по умолчанию в чистом профиле). Импортируйте карту и откройте локальный RX/MRX-реплей.
4. Для сравнения укажите версию, ID/название сложности, моды, PP и экран (HUD или результаты).

Windows 10/11 x64. Бета использует отдельный профиль morasooma-mosupp-210-beta (обычно %APPDATA% или перенаправленное хранилище framework), отдельный IPC, автообновление и регистрацию ассоциаций с ней не включаем. Не заменяйте ею основной клиент: в публичной базе отсутствует механизм отправки скоров Morasooma; серверный рейтинг и ранк карт этим билдом не меняются. Переменный рейт (Wind Up/Down) всё ещё идёт по старому пути: проверенная формула SDK получает только постоянный рейт.

## Сборка из патча

База: taziksfear/mosu, commit a008636b55d8a1a4d70c3aa18a53333fb4b99bb1.

```sh
git apply mosupp-2.1.0-beta.patch
dotnet publish osu.Desktop/osu.Desktop.csproj -c Release -r win-x64 --self-contained true \
  -p:RuntimeFrameworkVersion=10.0.12 -p:MosuPpPrivateBeta=true \
  -p:Version=2.1.0-beta -p:FileVersion=2.1.0.0 -p:AssemblyVersion=2.1.0.0 \
  -p:InformationalVersion=2.1.0-beta -p:PublishTrimmed=false -p:PublishSingleFile=false \
  -o beta-win-x64
```
