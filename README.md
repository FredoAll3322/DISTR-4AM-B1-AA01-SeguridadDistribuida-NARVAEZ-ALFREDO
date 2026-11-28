# Sistema Distribuido de Autenticación y Seguridad (AA01)

Módulo distribuido de identidad, seguridad, perfiles y notificaciones por correo real para la comercializadora de productos tecnológicos y electrónicos (continuación del caso de estudio AD01).

## Arquitectura

```mermaid
flowchart LR
    Cliente["Cliente / Navegador / Postman"] -->|"HTTPS / JSON + JWT"| Auth["Auth.Api (7001)<br/>AuthDB (Identity)"]
    Cliente -->|"HTTPS / JSON + JWT"| Usuarios["Usuarios.Api (7002)<br/>UsuariosDB (Perfiles)"]
    Auth -->|"IHttpClientFactory + X-Internal-Api-Key"| Usuarios
    Auth -->|"IHttpClientFactory + X-Internal-Api-Key"| Notif["Notificaciones.Api (7003)<br/>NotificacionesDB (EnviosCorreo)"]
    Usuarios -->|"IHttpClientFactory + X-Internal-Api-Key"| Notif
    Auth <-->|"OpenID Connect (openid, email, profile)"| Google["Google Identity"]
    Notif -->|"SMTP (TLS/SSL)"| Correo["Buzón de Correo Real"]
```

- **Auth.Api** (`https://localhost:7001`): Registro, login local, bloqueo por intentos fallidos, JWT, Google OpenID Connect, recuperación de contraseña y administración de usuarios/roles. Base de datos: `AuthDB`.
- **Usuarios.Api** (`https://localhost:7002`): Creación, consulta y edición de perfiles personales. Base de datos: `UsuariosDB`.
- **Notificaciones.Api** (`https://localhost:7003`): Envío de correos reales vía SMTP y registro de estado en `NotificacionesDB` (sin almacenar tokens ni contraseñas).

## Requisitos previos

- .NET 10 SDK
- SQL Server / LocalDB (`(localdb)\MSSQLLocalDB`)
- Cuenta de correo con contraseña de aplicación para SMTP (por ejemplo Gmail)
- Proyecto de prueba en Google Cloud Console (OAuth 2.0 / OpenID Connect)

## Configuración de Secretos (User Secrets)

> **Nota para evaluación / ejecución local:** Por seguridad y buenas prácticas, este repositorio **no incluye** claves JWT, contraseñas SMTP ni secretos OAuth de Google. Para ejecutar y probar la solución en un equipo local (incluyendo envío de correos reales y login con Google), configure sus propias credenciales de prueba mediante `dotnet user-secrets` o variables de entorno usando los siguientes comandos:

```powershell
# 1. Auth.Api
dotnet user-secrets init --project Auth.Api/Auth.Api.csproj
dotnet user-secrets set "Jwt:Key" "TU_CLAVE_JWT_DE_AL_MENOS_32_CARACTERES" --project Auth.Api/Auth.Api.csproj
dotnet user-secrets set "InternalAuth:ApiKey" "TU_CLAVE_INTERNA_COMPARTIDA" --project Auth.Api/Auth.Api.csproj
dotnet user-secrets set "SeedAdmin:Password" "TU_CLAVE_ADMIN_INICIAL" --project Auth.Api/Auth.Api.csproj
dotnet user-secrets set "Authentication:Google:ClientId" "TU_GOOGLE_CLIENT_ID" --project Auth.Api/Auth.Api.csproj
dotnet user-secrets set "Authentication:Google:ClientSecret" "TU_GOOGLE_CLIENT_SECRET" --project Auth.Api/Auth.Api.csproj

# 2. Usuarios.Api
dotnet user-secrets init --project Usuarios.Api/Usuarios.Api.csproj
dotnet user-secrets set "Jwt:Key" "TU_CLAVE_JWT_DE_AL_MENOS_32_CARACTERES" --project Usuarios.Api/Usuarios.Api.csproj
dotnet user-secrets set "InternalAuth:ApiKey" "TU_CLAVE_INTERNA_COMPARTIDA" --project Usuarios.Api/Usuarios.Api.csproj

# 3. Notificaciones.Api
dotnet user-secrets init --project Notificaciones.Api/Notificaciones.Api.csproj
dotnet user-secrets set "InternalAuth:ApiKey" "TU_CLAVE_INTERNA_COMPARTIDA" --project Notificaciones.Api/Notificaciones.Api.csproj
dotnet user-secrets set "Smtp:Usuario" "tu_correo@gmail.com" --project Notificaciones.Api/Notificaciones.Api.csproj
dotnet user-secrets set "Smtp:Clave" "tu_contrasena_de_aplicacion" --project Notificaciones.Api/Notificaciones.Api.csproj
dotnet user-secrets set "Smtp:Remitente" "tu_correo@gmail.com" --project Notificaciones.Api/Notificaciones.Api.csproj
```

## Migraciones y Ejecución

```powershell
dotnet ef database update --project Auth.Api/Auth.Api.csproj
dotnet ef database update --project Usuarios.Api/Usuarios.Api.csproj
dotnet ef database update --project Notificaciones.Api/Notificaciones.Api.csproj
```

Levantar cada API en una terminal distinta:

```powershell
dotnet run --project Notificaciones.Api/Notificaciones.Api.csproj --launch-profile https
dotnet run --project Usuarios.Api/Usuarios.Api.csproj --launch-profile https
dotnet run --project Auth.Api/Auth.Api.csproj --launch-profile https
```

## Configuración de Google Cloud (OpenID Connect)

1. Crear un proyecto de prueba en Google Cloud Console.
2. En **APIs y servicios > Pantalla de consentimiento de OAuth**, configurar tipo **Externo** y agregar tu correo en **Usuarios de prueba**.
3. En **Credenciales > Crear credenciales > ID de cliente de OAuth**, elegir **Aplicación web**.
4. Registrar como URI de redirección autorizada:
   `https://localhost:7001/signin-google`
5. Copiar `ClientId` y `ClientSecret` en User Secrets de `Auth.Api`.
6. Abrir `https://localhost:7001/index.html` y presionar **Ingresar con Google**.

## Configuración de Correo Real (SMTP con Gmail)

1. Ingresar a tu cuenta de Google en **Gestionar tu cuenta de Google > Seguridad**.
2. Activar la **Verificación en 2 pasos** (requisito de Google para generar claves SMTP).
3. Entrar a **Contraseñas de aplicaciones**, crear una nueva (ej. `NotificacionesApi`) y copiar la clave de 16 caracteres.
4. Guardar tu correo y esa clave en User Secrets de `Notificaciones.Api` (`Smtp:Usuario`, `Smtp:Clave` y `Smtp:Remitente`) usando los comandos indicados arriba.

## Documentación de Flujos Distribuidos

| Flujo | API Iniciadora | API Receptora | Endpoint y Método | DTO / JSON | Respuesta Esperada | Manejo de Errores |
| :--- | :--- | :--- | :--- | :--- | :--- | :--- |
| 1. Registro y creación de perfil | `Auth.Api` | `Usuarios.Api` | `POST /api/usuarios` | `CrearPerfilDto` (`usuarioId`, `nombreCompleto`, `correo`, `telefono`, `ciudad`, `direccion`) | `201 Created` | Si `Usuarios.Api` falla o hace timeout, `Auth.Api` elimina el usuario en `AuthDB` (compensación) y responde `408`/`503`. |
| 2. Correo de bienvenida | `Auth.Api` | `Notificaciones.Api` | `POST /api/notificaciones/enviar` | `EnviarCorreoDto` (`usuarioId`, `destinatario`, `asunto`, `cuerpoHtml`, `tipo`) | `200 OK` | Si falla, registra el error sin exponer datos sensibles; no revierte el registro ya creado. |
| 3. Inicio de sesión y consulta de perfil | Cliente -> `Auth.Api` | `Usuarios.Api` | `POST /api/auth/login` -> `GET /api/usuarios/mi-perfil` | `LoginDto` (`correo`, `contrasena`) -> Bearer JWT | `200 OK` con JWT y perfil | `401` si credenciales inválidas o sin token; `423` tras 3 intentos fallidos. |
| 4. Acceso con Google (OIDC) | Navegador -> `Auth.Api` | `Usuarios.Api` (si es nuevo) | `GET /api/auth/google-login` -> `POST /api/usuarios` | Claims `sub`, `email`, `name` | JWT local con rol `Cliente` | Rechaza si `email_verified` es falso o si existe cuenta local previa sin vincular. |
| 5. Recuperación de contraseña | `Auth.Api` | `Notificaciones.Api` | `POST /api/auth/olvide-contrasena` -> `POST /api/notificaciones/enviar` | `OlvideContrasenaDto` (`correo`) -> `EnviarCorreoDto` | `200 OK` genérico + correo real | No expone el token en respuesta ni logs; si falla SMTP responde `503`. |
| 6. Gestión de perfil y administración | Cliente / Admin | `Usuarios.Api` / `Auth.Api` | `PUT /api/usuarios/mi-perfil`, `PUT /api/admin/usuarios/{id}/rol` | `ActualizarPerfilDto`, `CambiarRolDto` | `200 OK` | `403` si un `Cliente` intenta acceder a rutas administrativas o perfiles ajenos; protege al último `Administrador` activo. |

## Pruebas en Postman

Importa los archivos ubicados en la carpeta `Postman/`:
- `SeguridadDistribuida.postman_collection.json`
- `LocalDev.postman_environment.json`
