# Prompt 04 Completion Report

Implemented JWT authentication, PBKDF2 password hashing, opaque hashed refresh tokens with rotation/revocation, password recovery/change, email-verification persistence, login rate limiting, tenant/shop selection, tenant-scoped RBAC, Angular auth screens, route protection, authorization interception, automatic refresh, and permission-based UI support.

Migration: `AddAuthenticationAndAuthorization` creates `roles`, `permissions`, `role_permissions`, `user_roles`, `refresh_tokens`, `password_reset_tokens`, and `email_verification_tokens`. Fixed-ID EF seed data makes roles, permissions, and mappings idempotent. `user_roles` has forced PostgreSQL RLS.

Production pending: replace the development email sender, provision separate migration/runtime database roles, and store JWT signing material in the deployment secret manager. No Prompt 05 functionality is included.
