"use server";

import { revalidatePath } from "next/cache";
import { createRole, deleteRole, updateRole, type FieldErrors } from "@/lib/api-client";

const PAGE = "/roller";
const GENEL_HATA = "İşlem şu anda yapılamıyor. Lütfen biraz sonra yeniden deneyin.";
const BULUNAMADI = "Rol bulunamadı.";

export type RolKayitState = {
  /** Her gönderimde artar: alanlar ve mesaj sonuca göre yeniden kurulur (0016/0017 deseni). */
  deneme: number;
  done?: boolean;
  errors?: FieldErrors;
  message?: string;
  /** Reddedilen kayıtta girilen değerler pencerede kalır. */
  value?: { name: string; permissions: string[] };
};

/**
 * Rol ekleme ve düzenleme (Spec 0023, R-2, AC-11). Kurallar backend'dedir: boş/uzun/kullanılan ad `name` alan hatası
 * olarak gelir; sabit rol 409 ile, sebebi başlıkta gelir. Düzenlenen rol bu arada silinmişse "Rol bulunamadı." ve liste
 * yeniden doğrulanır (pencere kapanınca liste güncel olur).
 */
export async function rolKaydetAction(previous: RolKayitState, form: FormData): Promise<RolKayitState> {
  const deneme = previous.deneme + 1;
  const id = String(form.get("id") ?? "");
  const value = { name: String(form.get("name") ?? ""), permissions: form.getAll("permissions").map(String) };
  const result = id ? await updateRole(id, value, PAGE) : await createRole(value, PAGE);
  if (result.ok) {
    revalidatePath(PAGE);
    return { deneme, done: true };
  }
  if (result.kind === "validation") {
    return { deneme, value, errors: result.errors };
  }
  if (result.kind === "conflict") {
    return { deneme, value, message: result.message };
  }
  if (result.kind === "notFound") {
    revalidatePath(PAGE);
    return { deneme, value, message: BULUNAMADI };
  }
  return { deneme, value, message: GENEL_HATA };
}

export type RolSilState = { deneme: number; done?: boolean; message?: string };

/**
 * Rol silme (Spec 0023, R-3, AC-11). Kullanıcısı olan rol 409 ile, kullanıcı sayısı başlıkta reddedilir; hatada
 * pencere açık kalır ve rol değişmez.
 */
export async function rolSilAction(previous: RolSilState, form: FormData): Promise<RolSilState> {
  const deneme = previous.deneme + 1;
  const result = await deleteRole(String(form.get("id") ?? ""), PAGE);
  if (result.ok) {
    revalidatePath(PAGE);
    return { deneme, done: true };
  }
  if (result.kind === "conflict") {
    return { deneme, message: result.message };
  }
  if (result.kind === "notFound") {
    revalidatePath(PAGE);
    return { deneme, message: BULUNAMADI };
  }
  return { deneme, message: GENEL_HATA };
}
