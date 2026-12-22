// 6. hafta: SignalR ile canlı müzayede
// - Detay sayfası açıkken o müzayedenin grubuna katılır, yeni teklifi sayfa yenilenmeden gösterir.
// - Giriş yapmış kullanıcıya, teklifi geçildiğinde hangi sayfada olursa olsun bildirim çıkar.
// - Geri sayım için sunucu saatiyle tarayıcı saati arasındaki fark ölçülür (site.js: sunucuSaatFarki).
// 7. hafta: rezerv göstergesi canlı güncellenir; müzayede kapanınca (MuzayedeKapatmaServisi) sayfa sonucu gösterir,
// kazanana da hangi sayfada olursa olsun bildirim çıkar.
// Ana sayfa, liste ve takip listesi: [data-ilan] taşıyan kart ve satırlarda fiyat ile teklif sayısı canlı değişir.
(function () {
    if (typeof signalR === 'undefined') return;

    var sayfa = document.querySelector('[data-muzayede-id]');
    var muzayedeId = sayfa ? parseInt(sayfa.getAttribute('data-muzayede-id'), 10) : null;
    var girisli = document.body.getAttribute('data-girisli') === '1';
    var ilanlarVar = document.querySelector('[data-ilan], [data-canli-bolum]') !== null;
    if (!muzayedeId && !girisli && !ilanlarVar) return;

    var tl = new Intl.NumberFormat('tr-TR', { maximumFractionDigits: 0 });
    function para(tutar) { return tl.format(tutar) + ' ₺'; }
    function tarih(deger, saniyeli) {
        var secenek = { day: '2-digit', month: '2-digit', year: 'numeric', hour: '2-digit', minute: '2-digit' };
        if (saniyeli) secenek.second = '2-digit';
        return new Date(deger).toLocaleString('tr-TR', secenek).replace(',', '');
    }
    function yaz(id, metin) {
        var alan = document.getElementById(id);
        if (alan) alan.textContent = metin;
    }

    var mesajZamanlayici;
    function canliMesaj(metin) {
        var alan = document.getElementById('canli-mesaj');
        if (!alan) return;
        alan.textContent = metin;
        alan.hidden = false;
        clearTimeout(mesajZamanlayici);
        mesajZamanlayici = setTimeout(function () { alan.hidden = true; }, 8000);
    }

    var baglanti = new signalR.HubConnectionBuilder()
        .withUrl('/hubs/muzayede')
        .withAutomaticReconnect()
        .build();

    // Aynı müzayedeyi izleyen herkese gelen yeni teklif
    baglanti.on('YeniTeklif', function (t) {
        if (t.muzayedeId !== muzayedeId) return;

        yaz('fiyat-etiket', 'GÜNCEL TEKLİF');
        yaz('guncel-fiyat', para(t.tutar));
        yaz('teklif-sayisi', t.teklifSayisi + ' teklif');
        yaz('en-az-not', 'En az ' + para(t.enAzTeklif) + ' · Teklif geri alınamaz.');
        yaz('bitis-zamani', tarih(t.bitisZamani));
        yaz('fis-bitis', tarih(t.bitisZamani));

        var fiyat = document.getElementById('guncel-fiyat');
        if (fiyat) {
            fiyat.classList.remove('fiyat-parla');
            void fiyat.offsetWidth; // animasyonu baştan başlatmak için
            fiyat.classList.add('fiyat-parla');
        }

        // Teklif formundaki en az tutar ve hızlı artış düğmeleri (Detay.cshtml)
        if (window.teklifFormuEnAz) window.teklifFormuEnAz(t.enAzTeklif);

        // Rezerv göstergesi (rezervsiz ilanda null gelir, gösterge değişmez)
        var rezerv = document.getElementById('rezerv-durum');
        if (rezerv && t.rezervKarsilandi !== null && t.rezervKarsilandi !== undefined) {
            var yeniDurum = t.rezervKarsilandi ? 'karsilandi' : 'karsilanmadi';
            if (rezerv.getAttribute('data-durum') !== yeniDurum) {
                rezerv.setAttribute('data-durum', yeniDurum);
                rezerv.textContent = t.rezervKarsilandi ? 'REZERV KARŞILANDI' : 'REZERV KARŞILANMADI';
                rezerv.classList.remove('degisti');
                void rezerv.offsetWidth;
                rezerv.classList.add('degisti');
            }
        }

        var sayac = document.getElementById('detay-geri-sayim');
        if (sayac) {
            sayac.setAttribute('data-bitis', t.bitisZamani);
            geriSayimGuncelle();
        }

        var liste = document.getElementById('teklif-gecmisi');
        if (liste) {
            liste.querySelectorAll('.teklif-en-yuksek').forEach(function (li) { li.classList.remove('teklif-en-yuksek', 'teklif-yeni'); });
            liste.querySelectorAll('.teklif-rozet').forEach(function (r) { r.remove(); });
            var li = document.createElement('li');
            li.className = 'teklif-en-yuksek teklif-yeni';
            function hucre(sinif, metin) {
                var span = document.createElement('span');
                span.className = sinif;
                span.textContent = metin;
                li.appendChild(span);
                return span;
            }
            hucre('teklif-no', '1');
            var veren = hucre('teklif-veren', t.teklifVeren);
            var rozet = document.createElement('span');
            rozet.className = 'teklif-rozet';
            rozet.textContent = 'EN YÜKSEK';
            veren.appendChild(rozet);
            if (t.otomatik) {
                var oto = document.createElement('span');
                oto.className = 'teklif-oto';
                oto.textContent = 'OTOMATİK';
                veren.appendChild(oto);
            }
            hucre('teklif-tutar', para(t.tutar));
            hucre('teklif-zaman', 'az önce').title = tarih(t.zaman, true);
            liste.prepend(li);
            liste.querySelectorAll('.teklif-no').forEach(function (no, i) { no.textContent = i + 1; });
            liste.hidden = false;
            var bos = document.getElementById('teklif-yok');
            if (bos) bos.remove();
        }

        canliMesaj(t.uzatildi
            ? 'Son dakikada ' + para(t.tutar) + ' teklif geldi, süre 2 dakika uzadı.'
            : 'Yeni teklif: ' + para(t.tutar));
    });

    // Sağ altta birkaç saniye kalan bildirim; başka bir ilan içinse "İlana git" bağlantısı eklenir.
    function bildirimGoster(metin, ilanId) {
        var kutu = document.createElement('div');
        kutu.className = 'canli-bildirim';
        kutu.setAttribute('role', 'alert');
        var yazi = document.createElement('span');
        yazi.textContent = metin;
        kutu.appendChild(yazi);
        if (ilanId !== muzayedeId) {
            var link = document.createElement('a');
            link.href = '/Muzayedeler/Detay/' + ilanId;
            link.textContent = 'İlana git';
            kutu.appendChild(link);
        }
        var kapat = document.createElement('button');
        kapat.type = 'button';
        kapat.setAttribute('aria-label', 'Bildirimi kapat');
        kapat.textContent = '×';
        kapat.addEventListener('click', function () { kutu.remove(); });
        kutu.appendChild(kapat);
        document.body.appendChild(kutu);
        setTimeout(function () { kutu.remove(); }, 10000);
    }

    // Sadece teklifi geçilen kullanıcıya gelir
    baglanti.on('TeklifinizGecildi', function (b) {
        var metin = '"' + b.baslik + '" için teklifiniz geçildi. Yeni teklif: ' + para(b.yeniTutar);
        if (b.muzayedeId === muzayedeId) {
            canliMesaj(metin);
            // 8. hafta: otomatik teklif kutusundaki "ÖNDESİN" rozeti de sayfa yenilenmeden değişir
            var oto = document.querySelector('.otomatik-durum');
            if (oto) {
                oto.classList.remove('onde');
                oto.classList.add('geride');
                oto.textContent = 'GEÇİLDİN';
            }
        }
        bildirimGoster(metin, b.muzayedeId);
    });

    // Sadece otomatik teklifi az önce verilen kullanıcıya gelir (geçildikten hemen sonra öne geçtiyse)
    baglanti.on('OtomatikTeklifinizOnde', function (b) {
        if (b.muzayedeId !== muzayedeId) return;
        var oto = document.querySelector('.otomatik-durum');
        if (oto) {
            oto.classList.remove('geride');
            oto.classList.add('onde');
            oto.textContent = 'ÖNDESİN';
        }
    });

    // "Son teklif" satırındaki zaman: az önce, 4 dk önce, 2 saat önce
    function sonTeklifZamani() {
        var satir = document.getElementById('son-teklif');
        if (!satir || satir.hidden) return;
        var dakika = Math.floor((Date.now() + sunucuSaatFarki - new Date(satir.getAttribute('data-zaman')).getTime()) / 60000);
        yaz('son-teklif-zaman', dakika < 1 ? 'az önce' : dakika < 60 ? dakika + ' dk önce' : Math.floor(dakika / 60) + ' saat önce');
    }
    sonTeklifZamani();
    setInterval(sonTeklifZamani, 30000);

    // Herhangi bir ilana gelen teklif: o ilanın bu sayfadaki kartı ya da satırı güncellenir.
    baglanti.on('GenelTeklif', function (t) {
        document.querySelectorAll('[data-ilan="' + t.muzayedeId + '"]').forEach(function (kart) {
            var fiyat = kart.querySelector('[data-ilan-fiyat]');
            fiyat.textContent = para(t.tutar);
            fiyat.classList.remove('fiyat-degisti');
            void fiyat.offsetWidth; // animasyonu baştan başlatmak için
            fiyat.classList.add('fiyat-degisti');
            var sayi = kart.querySelector('[data-ilan-teklif]');
            if (sayi) sayi.textContent = t.teklifSayisi + ' teklif';
            var etiket = kart.querySelector('[data-ilan-etiket]');
            if (etiket) etiket.textContent = 'Güncel teklif';
            kart.querySelector('[data-bitis]').setAttribute('data-bitis', t.bitisZamani);
        });

        var satir = document.getElementById('son-teklif');
        if (satir) {
            satir.setAttribute('data-zaman', t.zaman);
            satir.hidden = false;
            yaz('son-teklif-ilan', t.baslik);
            yaz('son-teklif-tutar', para(t.tutar));
            sonTeklifZamani();
        }
    });

    // Ana sayfadaki ve listedeki bölümleri sunucudan yeniden alır (kapanan ilanın yerine sıradaki gelsin).
    function bolumleriYenile() {
        var bolumler = document.querySelectorAll('[data-canli-bolum]');
        if (bolumler.length === 0) return;
        fetch(window.location.href).then(function (y) {
            if (!y.ok) throw new Error('HTTP ' + y.status);
            return y.text();
        }).then(function (html) {
            var yeni = new DOMParser().parseFromString(html, 'text/html');
            bolumler.forEach(function (bolum) {
                var karsilik = yeni.getElementById(bolum.id);
                if (karsilik) bolum.replaceWith(karsilik); else bolum.remove();
            });
            geriSayimGuncelle();
            sonTeklifZamani();
        }).catch(function (hata) { console.error('İlanlar yenilenemedi', hata); });
    }

    // Süre dolup müzayede kapanınca izleyen herkese gelir: sonuç (Satıldı / Satılmadı) sayfada gösterilsin.
    baglanti.on('MuzayedeKapandi', function (k) {
        if (k.muzayedeId !== muzayedeId) {
            if (document.querySelector('[data-ilan="' + k.muzayedeId + '"]')) bolumleriYenile();
            return;
        }
        window.location.reload();
    });

    // Sadece kazanan kullanıcıya gelir
    baglanti.on('MuzayedeyiKazandiniz', function (k) {
        bildirimGoster('Tebrikler! "' + k.baslik + '" müzayedesini ' + para(k.tutar) + ' ile kazandınız.', k.muzayedeId);
    });

    // Sunucu saatini sorar, gidiş-dönüş süresinin yarısını ağ gecikmesi sayarak farkı hesaplar.
    function saatEsitle() {
        var gonderim = Date.now();
        return baglanti.invoke('SunucuSaati').then(function (sunucu) {
            var donus = Date.now();
            sunucuSaatFarki = new Date(sunucu).getTime() - (gonderim + donus) / 2;
            geriSayimGuncelle();
        });
    }

    function hazirla() {
        var isler = [saatEsitle()];
        if (muzayedeId) isler.push(baglanti.invoke('MuzayedeyeKatil', muzayedeId));
        if (ilanlarVar) isler.push(baglanti.invoke('GeneleKatil'));
        return Promise.all(isler);
    }

    baglanti.onreconnected(function () {
        bolumleriYenile(); // bağlantı koptuğunda kaçan teklifler
        return hazirla();
    });
    baglanti.start().then(hazirla).catch(function (hata) { console.error('SignalR bağlantısı kurulamadı', hata); });
})();
