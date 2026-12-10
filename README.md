# Döviz & Altın Masaüstü Widget & Canlı Duvar Kağıdı

Windows masaüstünde widget veya otomatik güncellenen **canlı duvar kağıdı** olarak çalışan, anlık **USD**, **EUR** ve **Gram Altın** kurlarını takip eden hafif masaüstü uygulaması.

## Özellikler

- **8 Entegre Kaynak (Canlı Veri):**
  - **Serbest Piyasa** (Alış / Satış / Son / Düne Göre Değişim % ve ₺ / Resmi Gün İçi Aralık)
  - **Kapalıçarşı** (Alış / Satış / Son / Düne Göre Değişim % ve ₺ / Resmi Gün İçi Aralık)
  - **TCMB (Merkez Bankası)** (`today.xml` resmi döviz alış-satış ve bir önceki iş gününe göre resmi değişim %)
  - **5 Büyük Banka:** Ziraat Bankası, Garanti BBVA, Akbank, Yapı Kredi, VakıfBank (Alış, Satış, Makas %, Düne Göre Değişim %)
- **Tıklanabilir Gün İçi Hareket Aralığı & Detay Paneli:**
  - USD, EUR veya Gram Altın kartına ya da tablodaki herhangi bir banka/piyasa satırına tıkladığınızda **Gün İçi Hareket Aralığı** (En Düşük – Anlık Pozisyon – En Yüksek) çubuğu, **Düne Göre Değişim Oranı**, **Dünkü Kapanış Referansı** ve gün içi **Mini Hareket Grafiği (Sparkline)** görüntülenir.
- **Gerçek Windows Duvar Kağıdı Modu & Ayarlar Sekmesi:**
  - **Duvar Kağıdı & Ayarlar** sekmesinden canlı önizleme ile panelin **konumunu** (Sol/Sağ/Orta hazır konumlar + X/Y % kaydırıcıları), **boyutunu** (%65–%160 ölçek), **şeffaflığını**, **arka plan görselini** (mevcut duvar kağıdınız, koyu finans teması veya özel görsel) ve **içeriğini** (USD, EUR, Altın, Serbest Piyasa, Kapalıçarşı, TCMB, bankalar, % değişim, gün içi aralık, alış/satış) özelleştirebilirsiniz.
  - İlk uygulamadan önce mevcut duvar kağıdınız yedeklenir; **Orijinale Dön** düğmesiyle tek tıkla eski duvar kağıdınıza dönebilirsiniz.
- **Masaüstü Widget Davranışı:**
  - Sürüklenebilir çerçevesiz koyu cam tasarım, **Normal / Her Zaman Üstte / Masaüstüne Sabitle** modları, sistem tepsisi (tray) desteği ve **Windows ile Başlat** seçeneği.

## Çalıştırma ve Derleme

Doğrudan çalıştırmak için:
- `C:\Users\Atarici\Documents\Projelerim\DovizWidget\DovizWidget.exe`

Kaynak koddan yeniden derlemek için (.NET Framework 4.8 yerleşik `csc.exe` kullanır, ek kurulum gerekmez):
```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```
