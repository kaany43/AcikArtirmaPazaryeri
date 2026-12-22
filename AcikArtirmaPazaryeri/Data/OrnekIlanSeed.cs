using System.Text.Json;
using System.Text.Json.Serialization;
using AcikArtirmaPazaryeri.Models;
using AcikArtirmaPazaryeri.Pages.Satici;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace AcikArtirmaPazaryeri.Data
{
    // Sunum için örnek satıcılar, alıcılar, ilanlar ve teklifler.
    // Veriler Data/OrnekIlanlar.json dosyasında, fotoğraflar wwwroot/ornek-ilanlar klasöründe.
    // Uygulama her açıldığında:
    //  1) Örnek satıcı ve alıcı hesapları yoksa oluşturulur (şifresiz olduğu için bu hesaplarla giriş yapılamaz).
    //  2) JSON'daki ilan listesi veritabanındakinden farklıysa örnek ilanlar silinip baştan eklenir.
    //  3) Süresi dolmuş ya da kapanmış örnek ilanlar yeniden başlatılır, böylece site hep canlı görünür.
    //     Örnek alıcıların eski teklifleri silinir, gerçek kullanıcılarınki kalır.
    //  4) Yeni eklenen ve yeniden başlayan ilanlara örnek alıcılardan teklif geçmişi üretilir (OrnekTeklifUretici).
    public static class OrnekIlanSeed
    {
        private const int OtomatikTeklifliIlanSayisi = 6;

        private static readonly JsonSerializerOptions JsonAyarlari = new()
        {
            PropertyNameCaseInsensitive = true,
            Converters = { new JsonStringEnumConverter() }
        };

        public static async Task HazirlaAsync(AcikArtirmaPazaryeriDbContext context, UserManager<Kullanici> userManager,
            string icerikKlasoru, string wwwrootKlasoru, bool otomatikTeklifKoy)
        {
            var veri = await VeriyiOkuAsync(icerikKlasoru);
            if (veri == null)
            {
                return;
            }

            // 1) Örnek satıcılar
            var saticiIdleri = new Dictionary<string, string>();
            foreach (var s in veri.Saticilar)
            {
                var kullanici = await KullaniciHazirlaAsync(userManager, s.Eposta, s.Ad, s.Soyad, "Alici", "Satici");
                // Profil bilgileri JSON'dakiyle aynı tutulur.
                kullanici.Ad = s.Ad;
                kullanici.Soyad = s.Soyad;
                kullanici.FirmaAdi = s.FirmaAdi;
                kullanici.GuvenilirSaticiMi = s.GuvenilirMi;
                await userManager.UpdateAsync(kullanici);
                saticiIdleri[s.Anahtar] = kullanici.Id;
            }

            // Örnek alıcılar
            var aliciIdleri = new List<string>();
            foreach (var a in veri.Alicilar)
            {
                aliciIdleri.Add((await KullaniciHazirlaAsync(userManager, a.Eposta, a.Ad, a.Soyad, "Alici")).Id);
            }

            // Örnek otomatik teklif gerçek kullanıcının önüne geçebildiği için yalnızca canlı hareket açıkken durur
            // (Development ve OrnekHareket:Acik). Kapalıysa önceden kalanlar da silinir.
            if (!otomatikTeklifKoy)
            {
                await context.OtomatikTeklifler.Where(o => aliciIdleri.Contains(o.KullaniciId)).ExecuteDeleteAsync();
            }

            // Fotoğrafı klasörde olmayan ilan eklenmez; fotoğraf sonradan gelirse bir sonraki açılışta eklenir.
            var fotoKlasoru = Path.Combine(wwwrootKlasoru, "ornek-ilanlar");
            var hazirIlanlar = veri.Ilanlar
                .Where(i => i.Fotograflar.Count > 0 && i.Fotograflar.All(f => File.Exists(Path.Combine(fotoKlasoru, f))))
                .ToList();

            var idler = saticiIdleri.Values.ToList();
            var mevcutlar = await context.Muzayedeler.Where(m => idler.Contains(m.SaticiId)).ToListAsync();
            var simdi = DateTime.UtcNow;

            // 2) Liste değiştiyse baştan kur
            var ayniListe = mevcutlar.Count == hazirIlanlar.Count
                && mevcutlar.Select(m => m.Baslik).ToHashSet().SetEquals(hazirIlanlar.Select(i => i.Baslik));
            if (!ayniListe)
            {
                // Resimler, araç detayları, ekspertiz ve onay kayıtları veritabanında cascade ile silinir.
                context.Muzayedeler.RemoveRange(mevcutlar);
                await context.SaveChangesAsync();

                var kategoriler = await context.Kategoriler.ToListAsync();
                var modeller = await context.AracModelleri.Include(m => m.Marka).ToListAsync();
                var yeniler = new List<Muzayede>();
                for (var sira = 0; sira < hazirIlanlar.Count; sira++)
                {
                    var i = hazirIlanlar[sira];
                    var muzayede = new Muzayede
                    {
                        Baslik = i.Baslik,
                        Aciklama = i.Aciklama,
                        KategoriId = kategoriler.First(k => k.KategoriAdi == i.Kategori).KategoriId,
                        SaticiId = saticiIdleri[i.Satici],
                        Sehir = i.Sehir,
                        UrunDurumu = i.UrunDurumu,
                        BaslangicFiyati = i.BaslangicFiyati,
                        MinimumArtis = i.MinimumArtis,
                        RezervFiyati = i.RezervFiyati,
                        BaslangicZamani = simdi.AddHours(-i.BaslayaliSaat),
                        BitisZamani = simdi.AddHours(i.KalanSaat),
                        // İlan, açık artırma başlamadan birkaç saat ile birkaç gün önce oluşturulmuş görünsün.
                        OlusturmaZamani = simdi.AddHours(-Math.Max(i.BaslayaliSaat, 0) - 3 - sira % 40),
                        Durum = MuzayedeDurumu.Aktif,
                        MuzayedeResimleri = i.Fotograflar.Select((f, j) => new MuzayedeResmi
                        {
                            DosyaYolu = $"/ornek-ilanlar/{f}",
                            Sira = j,
                            KapakMi = j == 0
                        }).ToList()
                    };
                    if (i.Arac != null)
                    {
                        var a = i.Arac;
                        muzayede.AracDetaylari = new AracDetaylari
                        {
                            AracModeliId = modeller.First(m => m.Marka.MarkaAdi == a.Marka && m.ModelAdi == a.Model).AracModeliId,
                            Paket = a.Paket,
                            Yil = a.Yil,
                            Km = a.Km,
                            YakitTuru = a.Yakit,
                            VitesTuru = a.Vites,
                            KasaTipi = a.Kasa,
                            Renk = a.Renk,
                            SasiNo = a.SasiNo,
                            // Motosiklet, ATV ve UTV'de kaporta ekspertizi yok. Diğerlerinde listede olmayan parçalar orijinal.
                            EkspertizKalemleri = a.EkspertizYok
                                ? new List<EkspertizKalemi>()
                                : EkleModel.Parcalar.Select(p => new EkspertizKalemi
                                {
                                    Parca = p,
                                    Durum = a.Ekspertiz.TryGetValue(p, out var d) ? d : ParcaDurumu.Orijinal
                                }).ToList()
                        };
                    }
                    yeniler.Add(muzayede);
                }
                context.Muzayedeler.AddRange(yeniler);
                await context.SaveChangesAsync();
                await TeklifleriUretAsync(context, yeniler, aliciIdleri, simdi, otomatikTeklifKoy);
                return;
            }

            // 3) Süresi dolanları ve arka plan servisinin kapattıklarını (Satildi / Satilmadi) yeniden başlat
            var tanimlar = hazirIlanlar.ToDictionary(i => i.Baslik);
            var yenidenBaslayanlar = mevcutlar.Where(m => m.BitisZamani <= simdi
                || m.Durum == MuzayedeDurumu.Satildi || m.Durum == MuzayedeDurumu.Satilmadi).ToList();
            await OrnekTeklifleriSilAsync(context, yenidenBaslayanlar, aliciIdleri);
            foreach (var m in yenidenBaslayanlar)
            {
                var t = tanimlar[m.Baslik];
                m.BaslangicZamani = simdi.AddHours(-t.BaslayaliSaat);
                m.BitisZamani = simdi.AddHours(t.KalanSaat);
                m.Durum = MuzayedeDurumu.Aktif;
                m.KazananId = null;
            }
            await context.SaveChangesAsync();

            // 4) Hiç örnek teklif yoksa (bu özellik ilk kez çalışıyorsa) bütün ilanlara, varsa sadece yeniden başlayanlara üret
            var mevcutIdler = mevcutlar.Select(m => m.MuzayedeId).ToList();
            var ornekTeklifVar = await context.Teklifler
                .AnyAsync(t => mevcutIdler.Contains(t.MuzayedeId) && aliciIdleri.Contains(t.KullaniciId));
            await TeklifleriUretAsync(context, ornekTeklifVar ? yenidenBaslayanlar : mevcutlar, aliciIdleri, simdi, otomatikTeklifKoy);
        }

        // Canlı hareket servisi (OrnekHareketServisi) hangi hesapların örnek olduğunu buradan öğrenir.
        public static async Task<(List<string> SaticiIdleri, List<string> AliciIdleri)> KimlikleriGetirAsync(
            AcikArtirmaPazaryeriDbContext context, string icerikKlasoru)
        {
            var veri = await VeriyiOkuAsync(icerikKlasoru);
            if (veri == null)
            {
                return (new(), new());
            }
            var saticiEpostalari = veri.Saticilar.Select(s => s.Eposta).ToList();
            var aliciEpostalari = veri.Alicilar.Select(a => a.Eposta).ToList();
            return (
                await context.Users.Where(u => saticiEpostalari.Contains(u.Email!)).Select(u => u.Id).ToListAsync(),
                await context.Users.Where(u => aliciEpostalari.Contains(u.Email!)).Select(u => u.Id).ToListAsync());
        }

        private static async Task<OrnekVeri?> VeriyiOkuAsync(string icerikKlasoru)
        {
            var dosya = Path.Combine(icerikKlasoru, "Data", "OrnekIlanlar.json");
            return File.Exists(dosya)
                ? JsonSerializer.Deserialize<OrnekVeri>(await File.ReadAllTextAsync(dosya), JsonAyarlari)
                : null;
        }

        private static async Task<Kullanici> KullaniciHazirlaAsync(UserManager<Kullanici> userManager,
            string eposta, string ad, string soyad, params string[] roller)
        {
            var kullanici = await userManager.FindByEmailAsync(eposta);
            if (kullanici == null)
            {
                kullanici = new Kullanici { UserName = eposta, Email = eposta, EmailConfirmed = true, Ad = ad, Soyad = soyad };
                var sonuc = await userManager.CreateAsync(kullanici);
                if (!sonuc.Succeeded)
                {
                    throw new Exception($"Örnek kullanıcı oluşturulamadı: {string.Join(", ", sonuc.Errors.Select(e => e.Description))}");
                }
            }
            foreach (var rol in roller)
            {
                if (!await userManager.IsInRoleAsync(kullanici, rol))
                {
                    await userManager.AddToRoleAsync(kullanici, rol);
                }
            }
            return kullanici;
        }

        // Yalnızca örnek alıcıların tekliflerini siler; fiyat, kalan (gerçek) tekliflerin en yükseği olur.
        private static async Task OrnekTeklifleriSilAsync(AcikArtirmaPazaryeriDbContext context, List<Muzayede> ilanlar, List<string> aliciIdleri)
        {
            var idler = ilanlar.Select(m => m.MuzayedeId).ToList();
            var teklifler = await context.Teklifler.Where(t => idler.Contains(t.MuzayedeId)).ToListAsync();
            context.Teklifler.RemoveRange(teklifler.Where(t => aliciIdleri.Contains(t.KullaniciId)));
            context.OtomatikTeklifler.RemoveRange(await context.OtomatikTeklifler
                .Where(o => idler.Contains(o.MuzayedeId) && aliciIdleri.Contains(o.KullaniciId)).ToListAsync());

            foreach (var m in ilanlar)
            {
                m.GuncelFiyat = teklifler
                    .Where(t => t.MuzayedeId == m.MuzayedeId && !aliciIdleri.Contains(t.KullaniciId))
                    .Max(t => (decimal?)t.Tutar);
            }
        }

        // Teklifi olmayan ilanlara geçmiş üretir (bir kısmı bilerek tekliflsiz kalır) ve
        // istenirse bitişi en yakın birkaç ilana, öndeki örnek alıcı adına otomatik teklif koyar.
        private static async Task TeklifleriUretAsync(AcikArtirmaPazaryeriDbContext context, List<Muzayede> ilanlar, List<string> aliciIdleri, DateTime simdi, bool otomatikTeklifKoy)
        {
            var rastgele = Random.Shared;
            var kalanOtomatik = otomatikTeklifKoy
                ? OtomatikTeklifliIlanSayisi - await context.OtomatikTeklifler.CountAsync(o => aliciIdleri.Contains(o.KullaniciId))
                : 0;

            foreach (var m in ilanlar.Where(m => m.GuncelFiyat == null).OrderBy(m => m.BitisZamani))
            {
                if (rastgele.Next(6) == 0)
                {
                    continue;
                }
                // Az teklifli ilan çok, çok teklifli ilan az olsun diye karesi alınır: 1-20 arası.
                var sayi = 1 + (int)(Math.Pow(rastgele.NextDouble(), 2) * 20);
                // Geçmiş, tavanın altında kalır; canlı harekete ve gerçek tekliflere yer bırakır.
                var ustTavan = OrnekTeklifUretici.FiyatTavani(m);
                var tavan = m.BaslangicFiyati + (ustTavan - m.BaslangicFiyati) * (0.3m + (decimal)rastgele.NextDouble() * 0.4m);
                tavan = Math.Floor(tavan / m.MinimumArtis) * m.MinimumArtis;

                var teklifler = OrnekTeklifUretici.GecmisUret(m, aliciIdleri, sayi, tavan, simdi, rastgele);
                context.Teklifler.AddRange(teklifler);

                if (kalanOtomatik > 0 && teklifler.Count > 0)
                {
                    var son = teklifler[^1];
                    son.OtomatikMi = true;
                    context.OtomatikTeklifler.Add(new OtomatikTeklif
                    {
                        MuzayedeId = m.MuzayedeId,
                        KullaniciId = son.KullaniciId,
                        // Canlı hareketin tavanından yüksek: örnek teklifler bunu tüketmez, gerçek kullanıcıya da cevap verir.
                        UstSinir = ustTavan + 10 * m.MinimumArtis,
                        OlusturmaZamani = son.Zaman
                    });
                    kalanOtomatik--;
                }
            }
            await context.SaveChangesAsync();
        }

        // JSON dosyasının yapısı
        private record OrnekVeri(List<OrnekSatici> Saticilar, List<OrnekAlici> Alicilar, List<OrnekIlan> Ilanlar);

        private record OrnekSatici(string Anahtar, string Eposta, string Ad, string Soyad, string? FirmaAdi, bool GuvenilirMi);

        private record OrnekAlici(string Eposta, string Ad, string Soyad);

        private record OrnekIlan(
            string Satici, string Kategori, string Sehir, UrunDurumu UrunDurumu, string Baslik, string Aciklama,
            decimal BaslangicFiyati, decimal MinimumArtis, decimal? RezervFiyati,
            double KalanSaat,     // açık artırmanın bitmesine kalan süre
            double BaslayaliSaat, // kaç saat önce başladı (eksi değer: henüz başlamadı)
            List<string> Fotograflar, OrnekArac? Arac);

        private record OrnekArac(
            string Marka, string Model, string? Paket, int Yil, int Km, YakitTuru Yakit, VitesTuru Vites, KasaTipi Kasa,
            string Renk, string SasiNo, Dictionary<string, ParcaDurumu> Ekspertiz, bool EkspertizYok);
    }
}
