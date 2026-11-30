import type { Metadata } from "next";
import { UygulamaEkleFormu } from "./uygulama-ekle-formu";

export const metadata: Metadata = { title: "AIHub — Uygulama ekle" };

/**
 * "Uygulama ekle" ekranı (Spec 0015, CB-1): panelde izlenen uygulama eklemenin tek yeri. Ekran açılırken veri yüklemez;
 * yükleniyor, boş ya da hata hâli yoktur (E-5). Oturum denetimi middleware'dedir.
 */
export default function UygulamaEklePage() {
  return (
    <>
      <h1 className="mb-4 text-xl font-semibold">Uygulama ekle</h1>
      <UygulamaEkleFormu />
    </>
  );
}
