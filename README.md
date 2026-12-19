# MKAN — GitHub Yayınlama Rehberi

`MKANRelease` klasöründe arkadaşlarına dağıtacağın `MKAN.exe` ve mod paketleri hazırlanır.

## GitHub'a Nasıl Yüklenir?

1. GitHub'da **public** (herkese açık) yeni bir repo aç — örneğin: `mbc909/MKAN`
2. Bu repoya `MKANRelease/catalog.json` dosyasını (`main` branch'in köküne) yükle.
3. Aynı repoda **Releases -> Draft a new release** aç:
   - Tag: `v1.0.0` (scriptteki `-ReleaseTag` ile aynı olmalı)
   - Release dosyaları olarak şunları sürükle-bırak:
     - `MKANRelease/MKAN.exe`
     - `MKANRelease/packages/kozmos-1.0.0.zip`
     - `MKANRelease/packages/kozmos-ram-optimizer-1.0.0.zip`
     - `MKANRelease/packages/luna-multiplayer-kozmos-1.0.0.zip`
4. Arkadaşlarına sadece `MKAN.exe` dosyasını (veya doğrudan Release linkini) gönder!

## Mod Güncellediğinde Ne Yapacaksın?

1. Modu güncelledikten sonra sürümü artırarak paketleme scriptini çalıştır:
   ```powershell
   .\MKANSource\publish-mods.ps1 -ReleaseTag "v1.0.1" -LmpVersion "1.0.1"
   ```
2. Oluşan yeni `.zip` dosyasını GitHub'da yeni Release'e yükle.
3. Güncellenen `MKANRelease/catalog.json` dosyasını GitHub'daki `main` branch'e push'la / yükle.
4. Arkadaşların `MKAN.exe`'yi açtığında üstte **"GÜNCELLEME VAR"** uyarısı çıkacak ve **"Tek Tıkla Güncelle"** butonuyla indirecekler.
