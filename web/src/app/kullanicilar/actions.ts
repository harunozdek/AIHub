"use server";

import { revalidatePath } from "next/cache";
import { changeUserRole, createUser, setUserActive, type FieldErrors } from "@/lib/api-client";

export type CreateUserState = { errors?: FieldErrors; failed?: boolean; created?: string };

/**
 * Kullanıcı ekleme (Spec 0004, R-7, AC-7). Alan hataları backend'den alan adlarıyla gelir. Rol alanı yalnızca Süper Admin'in
 * formunda vardır (Spec 0023, R-6); öteki formda alan yoktur ve hiçbir rol gönderilmez.
 */
export async function kullaniciEkleAction(_previous: CreateUserState, form: FormData): Promise<CreateUserState> {
  const roleId = form.get("roleId");
  const input = {
    userName: String(form.get("userName") ?? ""),
    displayName: String(form.get("displayName") ?? ""),
    password: String(form.get("password") ?? ""),
    ...(roleId === null ? {} : { roleId: String(roleId) || undefined }),
  };
  const result = await createUser(input, "/kullanicilar");
  if (result.ok) {
    revalidatePath("/kullanicilar");
    return { created: input.userName };
  }
  if (result.kind === "validation") {
    // Review 2 R2-3 (F-6 ile tutarlı): seçilen rol bu arada silindiyse rol listesi yenilenir.
    if (result.errors.roleId) revalidatePath("/kullanicilar");
    return { errors: result.errors };
  }
  return { failed: true };
}

export type ChangeRoleState = { deneme: number; done?: boolean; message?: string };

/**
 * Kullanıcının rolünü değiştirme (Spec 0023, R-5). Kendi rolü ve son aktif Süper Admin backend'de 409 ile, sebebi
 * başlıkta olarak reddedilir; o metin gösterilir.
 */
export async function rolDegistirAction(previous: ChangeRoleState, form: FormData): Promise<ChangeRoleState> {
  const deneme = previous.deneme + 1;
  const result = await changeUserRole(String(form.get("id") ?? ""), String(form.get("roleId") ?? ""), "/kullanicilar");
  if (result.ok) {
    revalidatePath("/kullanicilar");
    return { deneme, done: true };
  }
  if (result.kind === "conflict") {
    return { deneme, message: result.message };
  }
  if (result.kind === "validation") {
    // Review 1 F-6: backend'in mesajı gösterilir ("Rol seçin." ya da seçilen rol bu arada silindiyse "Seçilen rol
    // bulunamadı."); liste yenilenir, pencere yeniden açılınca güncel roller gelir.
    revalidatePath("/kullanicilar");
    return { deneme, message: result.errors.roleId?.[0] ?? "Rol seçin." };
  }
  if (result.kind === "notFound") {
    revalidatePath("/kullanicilar");
    return { deneme, message: "Kullanıcı bulunamadı." };
  }
  return { deneme, message: "İşlem şu anda yapılamıyor. Lütfen biraz sonra yeniden deneyin." };
}

export type SetActiveState = { message?: string };

/** Pasifleştir / etkinleştir (Spec 0004, R-8). Kendini ve son aktif kullanıcıyı pasifleştirme backend'de reddedilir. */
export async function aktiflikAction(_previous: SetActiveState, form: FormData): Promise<SetActiveState> {
  const id = String(form.get("id") ?? "");
  const active = form.get("active") === "true";
  const result = await setUserActive(id, active, "/kullanicilar");
  if (result.ok) {
    revalidatePath("/kullanicilar");
    return {};
  }
  if (result.kind === "conflict") {
    return { message: result.message };
  }
  return { message: "İşlem şu anda yapılamıyor. Lütfen biraz sonra yeniden deneyin." };
}
