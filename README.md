# Döviz & Altın Masaüstü Widget

Windows masaüstünde çalışan, anlık **USD**, **EUR** ve **Gram Altın** kurlarını takip eden hafif ve modern masaüstü widget uygulaması.

## Özellikler

- **8 Entegre Kaynak (Canlı Veri):**
  - **Serbest Piyasa** (Alış / Satış / Son / Düne Göre Değişim % ve ₺ / Resmi Gün İçi Aralık)
  - **Kapalıçarşı** (Alış / Satış / Son / Düne Göre Değişim % ve ₺ / Resmi Gün İçi Aralık)
  - **TCMB (Merkez Bankası)** (`today.xml` resmi döviz alış-satış ve bir önceki iş gününe göre resmi değişim %)
  - **5 Büyük Banka:** Ziraat Bankası, Garanti BBVA, Akbank, Yapı Kredi, VakıfBank (Alış, Satış, Makas %, Düne Göre Değişim %)
- **Tıklanabilir Gün İçi Hareket Aralığı & Detay Paneli:**
  - USD, EUR veya Gram Altın kartına ya da tablodaki herhangi bir banka/piyasa satırına tıkladığınızda **Gün İçi Hareket Aralığı** (En Düşük – Anlık Pozisyon – En Yüksek) çubuğu, **Düne Göre Değişim Oranı**, **Dünkü Kapanış Referansı** ve gün içi **Mini Hareket Grafiği (Sparkline)** görüntülenir.
- **Masaüstü Widget Davranışı:**
  - Sürükleyip masaüstünde istediğiniz konuma yerleştirebilirsiniz (konum otomatik kaydedilir).
  - Üstteki sabitleme düğmesiyle **Normal**, **Her Zaman Üstte** veya **Masaüstüne Sabitle** (`Win+D` ile gizlenmeyen masaüstü katmanı) modları arasında geçiş yapabilirsiniz.
  - Sistem tepsisi (System Tray) simgesi üzerinden hızlı gizle/göster, yenileme sıklığı (15 sn – 5 dk), şeffaflık ayarı ve **Windows ile Başlat** seçeneği bulunur.

## Çalıştırma ve Derleme

Doğrudan çalıştırmak için:
- `C:\Users\Atarici\Documents\Projelerim\DovizWidget\DovizWidget.exe`

Kaynak koddan yeniden derlemek için (.NET Framework 4.8 yerleşik `csc.exe` kullanır, ek kurulum gerekmez):
```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```
