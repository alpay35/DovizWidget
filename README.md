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
- **Google Son Dakika Haberleri ([NewsService.cs](file:///C:/Users/Atarici/Documents/Projelerim/DovizWidget/src/NewsService.cs)):**
  - Kur bilgisinin hemen altında Google Haberler RSS üzerinden anlık **Gündem**, **Ekonomi** veya **Son Dakika** başlıklarını (kaynak ve saat bilgisiyle) gösterir.
  - Widget üzerinde herhangi bir habere tıklayarak tarayıcıda açabilir, Ayarlar sekmesinden duvar kağıdında gösterilecek haber sayısını (3–6) ve kategorisini seçebilirsiniz.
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

### Kod İmzalama (Code Signing)
Ticari bir Code Signing sertifikanız (PFX dosyası veya Windows Sertifika Deposu thumbprint'i) varsa `build.ps1` üzerinden doğrudan imzalayabilirsiniz (`signtool.exe` yoksa yerleşik PowerShell `Set-AuthenticodeSignature` kullanılır):
```powershell
# PFX sertifika dosyası ile
powershell -ExecutionPolicy Bypass -File .\build.ps1 -PfxPath "C:\yol\sertifika.pfx" -PfxPassword "sifre"

# Sertifika deposu thumbprint ile (örn. donanım token / Trusted Signing)
powershell -ExecutionPolicy Bypass -File .\build.ps1 -CertThumbprint "THUMBPRINT"
```

### MSIX / Microsoft Store Paketleme
`packaging/AppxManifest.xml`, `app.manifest` ve `assets/` altındaki Store logoları Microsoft Store (Desktop Bridge) dağıtımı için hazırdır. Microsoft Store'a yüklenen MSIX paketleri Microsoft tarafından imzalandığı için Windows 11 **Akıllı Uygulama Denetimi (Smart App Control)** açık bilgisayarlarda da ek sertifika satın almadan güvenle çalışır.

MSIX paketi üretmek için Windows SDK (`winget install Microsoft.WindowsSDK.10.0.26100`) kurulu iken:
```powershell
powershell -ExecutionPolicy Bypass -File .\packaging\package-msix.ps1 -Publisher "CN=XXXXXXXX-XXXX-XXXX-XXXX-XXXXXXXXXXXX"
```
