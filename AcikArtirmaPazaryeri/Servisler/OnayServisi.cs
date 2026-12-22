using System.Globalization;
using AcikArtirmaPazaryeri.Data;
using AcikArtirmaPazaryeri.Models;
using AcikArtirmaPazaryeri.Pages.Satici;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace AcikArtirmaPazaryeri.Servisler
{
    public enum KontrolDurumu { Gecti, Kaldi, Dikkat }
    public record KontrolSonucu(string Ad, KontrolDurumu Durum, string Not);

    // Kuralların ilan dışında ihtiyaç duyduğu bilgiler. Kurallar veritabanına ve vPIC'e dokunmasın diye ayrı.
    public record KontrolVerisi(VinSonucu? Vin, int? AyniVinIlanId, IReadOnlyList<decimal> BenzerFiyatlar, bool BaskaIlaniVar);

    // Onaya gönderilen ilanı kontrol eder: hepsi geçerse ilan yayına alınır, geçmezse gerekçesiyle kuyruğa düşer.
    public class OnayServisi
    {
        public const int EnAzFotograf = 3;
        // Fiyat karşılaştırması için gereken en az benzer ilan
        public const int EnAzBenzerIlan = 3;
        // Başlangıç fiyatı, benzer ilanların ortanca fiyatının bu katları arasında olmalı
        public const decimal FiyatAltKat = 0.3m;
        public const decimal FiyatUstKat = 3m;

        private readonly AcikArtirmaPazaryeriDbContext _context;
        private readonly VinServisi _vinServisi;
        private readonly IMemoryCache _bellek;

        public OnayServisi(AcikArtirmaPazaryeriDbContext context, VinServisi vinServisi, IMemoryCache bellek)
        {
            _context = context;
            _vinServisi = vinServisi;
            _bellek = bellek;
        }

        // Satıcı ilanı onaya gönderince çalışır. true: yayına alındı, false: yönetici kuyruğuna düştü.
        public async Task<bool> OnayaGonderAsync(int muzayedeId)
        {
            var ilan = await IlanSorgusu().FirstAsync(m => m.MuzayedeId == muzayedeId);
            var (onay, gerekce) = KararVer(await KontrolEtAsync(ilan));

            ilan.Durum = onay ? MuzayedeDurumu.Aktif : MuzayedeDurumu.OnayBekliyor;
            _context.OnayKayitlari.Add(new OnayKaydi
            {
                MuzayedeId = ilan.MuzayedeId,
                Sonuc = onay ? OnaySonucu.Onaylandi : OnaySonucu.KuyrugaAlindi,
                Gerekce = gerekce,
                OtomatikMi = true
            });
            await _context.SaveChangesAsync();
            return onay;
        }

        // Kontrollerin ve onay masasının ihtiyaç duyduğu bütün ilişkilerle birlikte ilan
        public IQueryable<Muzayede> IlanSorgusu() => _context.Muzayedeler
            .Include(m => m.Kategori)
                .ThenInclude(k => k.UstKategori)
            .Include(m => m.Satici)
            .Include(m => m.MuzayedeResimleri)
            .Include(m => m.AracDetaylari)
                .ThenInclude(a => a!.AracModeli)
                    .ThenInclude(am => am.Marka)
            .Include(m => m.AracDetaylari)
                .ThenInclude(a => a!.EkspertizKalemleri);

        // Onay masası da aynı kontrolleri gösterir.
        public async Task<List<KontrolSonucu>> KontrolEtAsync(Muzayede ilan)
        {
            VinSonucu? vin = null;
            int? ayniVin = null;
            var arac = ilan.AracDetaylari;
            if (arac != null)
            {
                var sasiNo = VinDuzenle(arac.SasiNo);
                if (VinBicimHatasi(sasiNo) == null)
                {
                    vin = await VinCozAsync(sasiNo);
                }
                // Form küçük harfi de kabul ediyor; iki taraf da büyük harfle karşılaştırılır.
                ayniVin = await _context.AracDetaylari
                    .Where(a => a.SasiNo.ToUpper() == sasiNo && a.MuzayedeId != ilan.MuzayedeId)
                    .Select(a => (int?)a.MuzayedeId)
                    .FirstOrDefaultAsync();
            }
            var baskaIlaniVar = await _context.Muzayedeler.AnyAsync(m => m.SaticiId == ilan.SaticiId && m.MuzayedeId != ilan.MuzayedeId);
            return Kurallar(ilan, new KontrolVerisi(vin, ayniVin, await BenzerFiyatlarAsync(ilan), baskaIlaniVar), DateTime.UtcNow);
        }

        // Bütün kontroller geçtiyse onay; yoksa geçmeyenler gerekçe olur.
        public static (bool Onay, string Gerekce) KararVer(List<KontrolSonucu> kontroller)
        {
            var gecmeyenler = kontroller.Where(k => k.Durum != KontrolDurumu.Gecti).ToList();
            if (gecmeyenler.Count == 0)
            {
                return (true, "Bütün kontroller geçti.");
            }
            var gerekce = string.Join("; ", gecmeyenler.Select(k => $"{k.Ad}: {k.Not}"));
            return (false, gerekce.Length > 500 ? gerekce[..500] : gerekce);
        }

        public static List<KontrolSonucu> Kurallar(Muzayede ilan, KontrolVerisi veri, DateTime simdi)
        {
            var sonuc = new List<KontrolSonucu>();
            if (ilan.AracDetaylari != null)
            {
                AracKurallari(sonuc, ilan.AracDetaylari, veri);
            }

            var foto = ilan.MuzayedeResimleri.Count;
            sonuc.Add(foto >= EnAzFotograf
                ? new("Fotoğraf", KontrolDurumu.Gecti, $"{foto} fotoğraf")
                : new("Fotoğraf", KontrolDurumu.Kaldi, $"{foto} fotoğraf, en az {EnAzFotograf} gerekli"));

            if (string.IsNullOrWhiteSpace(ilan.Baslik))
            {
                sonuc.Add(new("Zorunlu alanlar", KontrolDurumu.Kaldi, "Başlık eksik"));
            }
            else if (ilan.Kategori.AracKategorisiMi && ilan.AracDetaylari == null)
            {
                sonuc.Add(new("Zorunlu alanlar", KontrolDurumu.Kaldi, "Araç bilgileri eksik"));
            }
            else if (ilan.Aciklama.Trim().Length < 30)
            {
                sonuc.Add(new("Zorunlu alanlar", KontrolDurumu.Dikkat, $"Açıklama {ilan.Aciklama.Trim().Length} karakter"));
            }
            else
            {
                sonuc.Add(new("Zorunlu alanlar", KontrolDurumu.Gecti, "Hepsi dolu"));
            }

            sonuc.Add(FiyatKurali(ilan.BaslangicFiyati, veri.BenzerFiyatlar));

            var kalan = ilan.BitisZamani - simdi;
            sonuc.Add(kalan >= TimeSpan.FromHours(24)
                ? new("Bitiş tarihi", KontrolDurumu.Gecti, $"{(int)kalan.TotalDays} gün sonra")
                : new("Bitiş tarihi", KontrolDurumu.Dikkat, "1 günden az kaldı"));

            sonuc.Add(ilan.Satici.GuvenilirSaticiMi
                ? new("Satıcı", KontrolDurumu.Gecti, "Güvenilir satıcı")
                : new("Satıcı", KontrolDurumu.Dikkat, veri.BaskaIlaniVar ? "Güvenilir satıcı değil" : "İlk ilanı"));

            sonuc.Add(ilan.Kategori.OtomatikOnayAcikMi
                ? new("Kategori", KontrolDurumu.Gecti, "Otomatik onay açık")
                : new("Kategori", KontrolDurumu.Dikkat, "Otomatik onay kapalı"));
            return sonuc;
        }

        private static void AracKurallari(List<KontrolSonucu> sonuc, AracDetaylari arac, KontrolVerisi veri)
        {
            var vin = VinDuzenle(arac.SasiNo);
            var kisa = vin.Length > 13 ? $"{vin[..11]}…{vin[^2..]}" : vin;
            var hata = VinBicimHatasi(vin);
            if (hata != null)
            {
                sonuc.Add(new("VIN biçimi", KontrolDurumu.Kaldi, $"{kisa} · {hata}"));
            }
            else
            {
                // Kontrol hanesi Kuzey Amerika'da zorunlu, Avrupa'da değil; bu yüzden sadece dikkat.
                sonuc.Add(VinKontrolHanesiTutuyor(vin)
                    ? new("VIN biçimi", KontrolDurumu.Gecti, $"{kisa} · 17 hane, kontrol hanesi tutuyor")
                    : new("VIN biçimi", KontrolDurumu.Dikkat, $"{kisa} · kontrol hanesi tutmuyor"));
                sonuc.Add(VinUyumu(arac, veri.Vin));
            }

            sonuc.Add(veri.AyniVinIlanId == null
                ? new("VIN tekrarı", KontrolDurumu.Gecti, "Başka ilanda yok")
                : new("VIN tekrarı", KontrolDurumu.Kaldi, $"Bu VIN Lot {veri.AyniVinIlanId:D4}'da da var"));

            // Motosiklette kaporta ekspertizi yok
            if (arac.KasaTipi != KasaTipi.Motosiklet)
            {
                var eksik = EkleModel.Parcalar.Except(arac.EkspertizKalemleri.Select(e => e.Parca)).Count();
                sonuc.Add(eksik == 0
                    ? new("Ekspertiz", KontrolDurumu.Gecti, $"{EkleModel.Parcalar.Length} parça girilmiş")
                    : new("Ekspertiz", KontrolDurumu.Kaldi, $"{eksik} parça eksik"));
            }
        }

        // Şasi numarasından çözülen marka, model ve yıl ilandakiyle aynı mı?
        private static KontrolSonucu VinUyumu(AracDetaylari arac, VinSonucu? vin)
        {
            if (vin?.Marka == null)
            {
                return new("VIN–ilan uyumu", KontrolDurumu.Dikkat, "Şasi numarası vPIC'te çözülemedi");
            }
            var model = arac.AracModeli.ModelAdi;
            var farkli = new List<string>();
            if (!vin.Marka.Equals(arac.AracModeli.Marka.MarkaAdi, StringComparison.OrdinalIgnoreCase))
            {
                farkli.Add($"marka {vin.Marka}");
            }
            if (vin.Model != null && !model.Contains(vin.Model, StringComparison.OrdinalIgnoreCase)
                && !vin.Model.Contains(model, StringComparison.OrdinalIgnoreCase))
            {
                farkli.Add($"model {vin.Model}");
            }
            if (vin.Yil != null && vin.Yil != arac.Yil)
            {
                farkli.Add($"yıl {vin.Yil}");
            }
            if (farkli.Count > 0)
            {
                return new("VIN–ilan uyumu", KontrolDurumu.Kaldi, $"Şasiye göre {string.Join(", ", farkli)}");
            }
            return vin.Model == null || vin.Yil == null
                ? new("VIN–ilan uyumu", KontrolDurumu.Dikkat, "vPIC model ya da yıl bilgisi vermedi")
                : new("VIN–ilan uyumu", KontrolDurumu.Gecti, "Marka, model ve yıl tutuyor");
        }

        private static KontrolSonucu FiyatKurali(decimal fiyat, IReadOnlyList<decimal> benzerler)
        {
            if (benzerler.Count < EnAzBenzerIlan)
            {
                return new("Fiyat", KontrolDurumu.Dikkat, $"Karşılaştıracak benzer ilan az ({benzerler.Count})");
            }
            var ortanca = Ortanca(benzerler);
            var ortancaYazi = $"Benzer ilanların ortancası {ortanca.ToString("N0", CultureInfo.GetCultureInfo("tr-TR"))} ₺";
            var kat = fiyat / ortanca;
            if (kat < FiyatAltKat)
            {
                return new("Fiyat", KontrolDurumu.Kaldi, $"{ortancaYazi}, bu fiyat çok düşük");
            }
            return kat > FiyatUstKat
                ? new("Fiyat", KontrolDurumu.Kaldi, $"{ortancaYazi}, bu fiyat çok yüksek")
                : new("Fiyat", KontrolDurumu.Gecti, ortancaYazi);
        }

        // Ortalama yerine ortanca: tek bir aşırı pahalı ilan sonucu kaydırmasın.
        public static decimal Ortanca(IReadOnlyList<decimal> degerler)
        {
            var sirali = degerler.OrderBy(d => d).ToList();
            var orta = sirali.Count / 2;
            return sirali.Count % 2 == 1 ? sirali[orta] : (sirali[orta - 1] + sirali[orta]) / 2;
        }

        // Benzer ilan: araçta aynı model ve yakın yıl, yeterince yoksa aynı kategori; diğer ürünlerde aynı kategori.
        private async Task<List<decimal>> BenzerFiyatlarAsync(Muzayede ilan)
        {
            var yayindakiler = _context.Muzayedeler
                .Where(m => m.MuzayedeId != ilan.MuzayedeId
                    && (m.Durum == MuzayedeDurumu.Aktif || m.Durum == MuzayedeDurumu.Satildi));
            var arac = ilan.AracDetaylari;
            if (arac != null)
            {
                var ayniModel = await yayindakiler
                    .Where(m => m.AracDetaylari!.AracModeliId == arac.AracModeliId
                        && m.AracDetaylari.Yil >= arac.Yil - 3 && m.AracDetaylari.Yil <= arac.Yil + 3)
                    .Select(m => m.GuncelFiyat ?? m.BaslangicFiyati)
                    .ToListAsync();
                if (ayniModel.Count >= EnAzBenzerIlan)
                {
                    return ayniModel;
                }
            }
            return await yayindakiler
                .Where(m => m.KategoriId == ilan.KategoriId)
                .Select(m => m.GuncelFiyat ?? m.BaslangicFiyati)
                .ToListAsync();
        }

        // Onay masası her açıldığında vPIC'e gidilmesin. Servise ulaşılamadıysa kısa süre sonra yeniden denenir.
        private Task<VinSonucu?> VinCozAsync(string vin) => _bellek.GetOrCreateAsync($"vin:{vin}", async kayit =>
        {
            var sonuc = await _vinServisi.CozAsync(vin);
            kayit.AbsoluteExpirationRelativeToNow = sonuc == null ? TimeSpan.FromMinutes(1) : TimeSpan.FromHours(6);
            return sonuc;
        });

        private static string VinDuzenle(string sasiNo) => sasiNo.Trim().ToUpperInvariant();

        // 17 karakter, I/O/Q yok
        public static string? VinBicimHatasi(string vin)
        {
            if (vin.Length != 17) return $"{vin.Length} karakter, 17 olmalı";
            if (vin.IndexOfAny(new[] { 'I', 'O', 'Q' }) >= 0) return "I, O ya da Q harfi var";
            if (!vin.All(char.IsAsciiLetterOrDigit)) return "geçersiz karakter var";
            return null;
        }

        // 9. hane kontrol hanesi: harfler sayıya çevrilir, ağırlıklarla çarpılır, toplamın 11'e kalanı (10 → X)
        public static bool VinKontrolHanesiTutuyor(string vin)
        {
            const string harfler = "ABCDEFGHJKLMNPRSTUVWXYZ";
            int[] harfDegeri = { 1, 2, 3, 4, 5, 6, 7, 8, 1, 2, 3, 4, 5, 7, 9, 2, 3, 4, 5, 6, 7, 8, 9 };
            int[] agirlik = { 8, 7, 6, 5, 4, 3, 2, 10, 0, 9, 8, 7, 6, 5, 4, 3, 2 };
            var toplam = 0;
            for (var i = 0; i < 17; i++)
            {
                var c = vin[i];
                var deger = char.IsDigit(c) ? c - '0' : harfDegeri[harfler.IndexOf(c)];
                toplam += deger * agirlik[i];
            }
            var kalan = toplam % 11;
            return vin[8] == (kalan == 10 ? 'X' : (char)('0' + kalan));
        }
    }
}
