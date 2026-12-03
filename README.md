# CcnTecMic&Cam (Windows)

Android uygulamasından yerel ağ (Wi-Fi) veya USB üzerinden gelen mikrofon sesini ve isteğe bağlı kamera görüntüsünü alan, sesi işleyen ve sanal kamera üzerinden uygulamalarına aktaran Windows masaüstü bileşenidir.

> **Android Karşı Taraf:** Mobil istemci ve APK indirmek için [CcnTecMicCam-Android](https://github.com/tarikccn/CcnTecMicCam-Android) reposuna bakın.

## Özellikler

* **WebSocket Sunucu:** Android cihazdan gelen ses ve görüntü akışını gerçek zamanlı karşılama
* **Ses İşleme (`NAudio`):** Windows ses katmanı (`WASAPI` / `WinMM`) ile düşük gecikmeli ses çıkışı
* **Sanal Kamera (`softcam.dll`):** DirectShow sanal kamera sürücüsü kaydı ve desteği
* **Kolay Kurulum (`Inno Setup`):** Otomatik başlangıç seçeneği ve `softcam.dll` kayıt/kaldırma otomasyonu içeren `.iss` kurulum betiği

## Hızlı Kurulum (Kod Derlemeden — Hazır `.exe`)

1. **Releases** bölümüne gidin ve en güncel sürümdeki kurulum `.exe` dosyasını (`CcnTecMicCam_Setup_v1.0.exe`) indirin.
2. Kurulum dosyasını yönetici izniyle çalıştırın.
3. Kurulum sırasında isterseniz masaüstü kısayolu ve Windows başlangıcında otomatik başlatma seçeneklerini işaretleyin.
4. Kurulum bittiğinde **CcnMicApp.exe**'yi açın; görünen IP ve port bilgisini Android uygulamadaki ekrana girip bağlanın.

> **Not:** Kurulum dosyası ticari bir sertifikayla imzalanmamışsa Windows SmartScreen uyarısı gösterebilir; tüm proje ve kurulum betikleri açık kaynaklı olarak bu repoda incelenebilir.

![CcnTecMic&Cam Windows Arayüzü](CcnMicApp/Assets/windows-ui.png)