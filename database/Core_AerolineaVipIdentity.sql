/* ==========================================================================
 Core_AerolineaVipIdentity.sql
 SQL Server - SOLO identidad (ASP.NET Core Identity) - Aerol√≠nea VIP
 Primera entrega - Segundo Parcial - Grupo 6

 Crea la base AerolineaVIP_Identity_2P, las tablas de Identity (AspNetUsers,
 AspNetRoles, AspNetUserRoles, AspNetUserClaims, AspNetRoleClaims,
 AspNetUserLogins, AspNetUserTokens) generadas por la migraci√≥n
 InicialIdentity, y los datos iniciales: 4 roles (Superusuario, Administrador,
 Counter, Pasajero), 8 usuarios y sus roles.

 NOTA: la aplicaci√≥n tambi√©n aplica la migraci√≥n y crea roles/usuarios por
 c√≥digo al iniciar (Roles/RolesUsuarios.cs); este script es la referencia
 f√≠sica y permite crear la base sin ejecutar la aplicaci√≥n.
 Las entidades operacionales NO est√°n aqu√≠: viven en MongoDB
 (Init_MongoDB_AerolineaVIP.js).
========================================================================== */
IF DB_ID(N'AerolineaVIP_Identity_2P') IS NULL
    CREATE DATABASE [AerolineaVIP_Identity_2P];
GO
USE [AerolineaVIP_Identity_2P];
GO
SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
GO

IF OBJECT_ID(N'[__EFMigrationsHistory]') IS NULL
BEGIN
    CREATE TABLE [__EFMigrationsHistory] (
        [MigrationId] nvarchar(150) NOT NULL,
        [ProductVersion] nvarchar(32) NOT NULL,
        CONSTRAINT [PK___EFMigrationsHistory] PRIMARY KEY ([MigrationId])
    );
END;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130054746_InicialIdentity'
)
BEGIN
    CREATE TABLE [AspNetRoles] (
        [Id] nvarchar(450) NOT NULL,
        [Name] nvarchar(256) NULL,
        [NormalizedName] nvarchar(256) NULL,
        [ConcurrencyStamp] nvarchar(max) NULL,
        CONSTRAINT [PK_AspNetRoles] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130054746_InicialIdentity'
)
BEGIN
    CREATE TABLE [AspNetUsers] (
        [Id] nvarchar(450) NOT NULL,
        [Nombres] nvarchar(100) NOT NULL,
        [Apellidos] nvarchar(100) NOT NULL,
        [UserName] nvarchar(256) NULL,
        [NormalizedUserName] nvarchar(256) NULL,
        [Email] nvarchar(256) NULL,
        [NormalizedEmail] nvarchar(256) NULL,
        [EmailConfirmed] bit NOT NULL,
        [PasswordHash] nvarchar(max) NULL,
        [SecurityStamp] nvarchar(max) NULL,
        [ConcurrencyStamp] nvarchar(max) NULL,
        [PhoneNumber] nvarchar(max) NULL,
        [PhoneNumberConfirmed] bit NOT NULL,
        [TwoFactorEnabled] bit NOT NULL,
        [LockoutEnd] datetimeoffset NULL,
        [LockoutEnabled] bit NOT NULL,
        [AccessFailedCount] int NOT NULL,
        CONSTRAINT [PK_AspNetUsers] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130054746_InicialIdentity'
)
BEGIN
    CREATE TABLE [AspNetRoleClaims] (
        [Id] int NOT NULL IDENTITY,
        [RoleId] nvarchar(450) NOT NULL,
        [ClaimType] nvarchar(max) NULL,
        [ClaimValue] nvarchar(max) NULL,
        CONSTRAINT [PK_AspNetRoleClaims] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_AspNetRoleClaims_AspNetRoles_RoleId] FOREIGN KEY ([RoleId]) REFERENCES [AspNetRoles] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130054746_InicialIdentity'
)
BEGIN
    CREATE TABLE [AspNetUserClaims] (
        [Id] int NOT NULL IDENTITY,
        [UserId] nvarchar(450) NOT NULL,
        [ClaimType] nvarchar(max) NULL,
        [ClaimValue] nvarchar(max) NULL,
        CONSTRAINT [PK_AspNetUserClaims] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_AspNetUserClaims_AspNetUsers_UserId] FOREIGN KEY ([UserId]) REFERENCES [AspNetUsers] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130054746_InicialIdentity'
)
BEGIN
    CREATE TABLE [AspNetUserLogins] (
        [LoginProvider] nvarchar(128) NOT NULL,
        [ProviderKey] nvarchar(128) NOT NULL,
        [ProviderDisplayName] nvarchar(max) NULL,
        [UserId] nvarchar(450) NOT NULL,
        CONSTRAINT [PK_AspNetUserLogins] PRIMARY KEY ([LoginProvider], [ProviderKey]),
        CONSTRAINT [FK_AspNetUserLogins_AspNetUsers_UserId] FOREIGN KEY ([UserId]) REFERENCES [AspNetUsers] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130054746_InicialIdentity'
)
BEGIN
    CREATE TABLE [AspNetUserRoles] (
        [UserId] nvarchar(450) NOT NULL,
        [RoleId] nvarchar(450) NOT NULL,
        CONSTRAINT [PK_AspNetUserRoles] PRIMARY KEY ([UserId], [RoleId]),
        CONSTRAINT [FK_AspNetUserRoles_AspNetRoles_RoleId] FOREIGN KEY ([RoleId]) REFERENCES [AspNetRoles] ([Id]) ON DELETE CASCADE,
        CONSTRAINT [FK_AspNetUserRoles_AspNetUsers_UserId] FOREIGN KEY ([UserId]) REFERENCES [AspNetUsers] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130054746_InicialIdentity'
)
BEGIN
    CREATE TABLE [AspNetUserTokens] (
        [UserId] nvarchar(450) NOT NULL,
        [LoginProvider] nvarchar(128) NOT NULL,
        [Name] nvarchar(128) NOT NULL,
        [Value] nvarchar(max) NULL,
        CONSTRAINT [PK_AspNetUserTokens] PRIMARY KEY ([UserId], [LoginProvider], [Name]),
        CONSTRAINT [FK_AspNetUserTokens_AspNetUsers_UserId] FOREIGN KEY ([UserId]) REFERENCES [AspNetUsers] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130054746_InicialIdentity'
)
BEGIN
    CREATE INDEX [IX_AspNetRoleClaims_RoleId] ON [AspNetRoleClaims] ([RoleId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130054746_InicialIdentity'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [RoleNameIndex] ON [AspNetRoles] ([NormalizedName]) WHERE [NormalizedName] IS NOT NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130054746_InicialIdentity'
)
BEGIN
    CREATE INDEX [IX_AspNetUserClaims_UserId] ON [AspNetUserClaims] ([UserId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130054746_InicialIdentity'
)
BEGIN
    CREATE INDEX [IX_AspNetUserLogins_UserId] ON [AspNetUserLogins] ([UserId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130054746_InicialIdentity'
)
BEGIN
    CREATE INDEX [IX_AspNetUserRoles_RoleId] ON [AspNetUserRoles] ([RoleId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130054746_InicialIdentity'
)
BEGIN
    CREATE INDEX [EmailIndex] ON [AspNetUsers] ([NormalizedEmail]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130054746_InicialIdentity'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [UserNameIndex] ON [AspNetUsers] ([NormalizedUserName]) WHERE [NormalizedUserName] IS NOT NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130054746_InicialIdentity'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261130054746_InicialIdentity', N'9.0.22');
END;

COMMIT;
GO


/* ---------------- Datos iniciales: roles, usuarios y asignaci√≥n de roles ---------------- */

/* Contrase√±as acad√©micas de prueba (hash de ASP.NET Core Identity): ver README. */

SET QUOTED_IDENTIFIER ON;
IF NOT EXISTS (SELECT 1 FROM [AspNetRoles] WHERE [Id] = N'e3f09dd6-5092-43cb-b61d-899771d06c00') INSERT INTO [AspNetRoles] ([Id],[Name],[NormalizedName],[ConcurrencyStamp]) VALUES (N'e3f09dd6-5092-43cb-b61d-899771d06c00', N'Administrador', N'ADMINISTRADOR', N'');
IF NOT EXISTS (SELECT 1 FROM [AspNetRoles] WHERE [Id] = N'd30f474c-39b8-4e4d-ab22-83a8d76fb9ba') INSERT INTO [AspNetRoles] ([Id],[Name],[NormalizedName],[ConcurrencyStamp]) VALUES (N'd30f474c-39b8-4e4d-ab22-83a8d76fb9ba', N'Counter', N'COUNTER', N'');
IF NOT EXISTS (SELECT 1 FROM [AspNetRoles] WHERE [Id] = N'13e37be0-47ab-42bc-921e-0fc9a66e4a9f') INSERT INTO [AspNetRoles] ([Id],[Name],[NormalizedName],[ConcurrencyStamp]) VALUES (N'13e37be0-47ab-42bc-921e-0fc9a66e4a9f', N'Pasajero', N'PASAJERO', N'');
IF NOT EXISTS (SELECT 1 FROM [AspNetRoles] WHERE [Id] = N'ef095173-aa40-43c6-899e-7911fb8b98ee') INSERT INTO [AspNetRoles] ([Id],[Name],[NormalizedName],[ConcurrencyStamp]) VALUES (N'ef095173-aa40-43c6-899e-7911fb8b98ee', N'Superusuario', N'SUPERUSUARIO', N'');
IF NOT EXISTS (SELECT 1 FROM [AspNetUsers] WHERE [Id] = N'6e5b69bc-b466-4762-994f-8c5bca956abb') INSERT INTO [AspNetUsers] ([Id],[Nombres],[Apellidos],[UserName],[NormalizedUserName],[Email],[NormalizedEmail],[EmailConfirmed],[PasswordHash],[SecurityStamp],[ConcurrencyStamp],[PhoneNumberConfirmed],[TwoFactorEnabled],[LockoutEnabled],[AccessFailedCount]) VALUES (N'6e5b69bc-b466-4762-994f-8c5bca956abb', N'Diego Alejandro', N'Alcaciega Tigse', N'admin01', N'ADMIN01', N'admin@aerolineavip.ec', N'ADMIN@AEROLINEAVIP.EC', 1, N'AQAAAAIAAYagAAAAEK7XOE6o4QecSHnqQ8bJII/2m1Rg5E5ir/tDDcnt8nN4+CbYjeX/JHu2O/QpVWWffg==', N'ORAZ4ZKMG3CAXU2NSLA4DGWNTQBFHSXF', N'7267f24a-9060-4180-b004-7481a2cb8eab', 0, 0, 1, 0);
IF NOT EXISTS (SELECT 1 FROM [AspNetUsers] WHERE [Id] = N'7c1e4a20-0001-4b6e-9a01-000000000001') INSERT INTO [AspNetUsers] ([Id],[Nombres],[Apellidos],[UserName],[NormalizedUserName],[Email],[NormalizedEmail],[EmailConfirmed],[PasswordHash],[SecurityStamp],[ConcurrencyStamp],[PhoneNumberConfirmed],[TwoFactorEnabled],[LockoutEnabled],[AccessFailedCount]) VALUES (N'7c1e4a20-0001-4b6e-9a01-000000000001', N'Mariana Isabel', N'Cevallos Ortiz', N'cliente01', N'CLIENTE01', N'cliente01@gmail.com', N'CLIENTE01@GMAIL.COM', 1, N'AQAAAAIAAYagAAAAEDAPJNDWci/PBoXd0XKP29TZKVsJ0fAt8O5IYJuP6JoX+V4jDGbAD9iT50MsQ11Z2w==', N'6D7MP5RPXESVONW2MFIDKEDDEASOOBZE', N'ea3f464f-9ee4-46db-aa74-b9de8797792e', 0, 0, 1, 0);
IF NOT EXISTS (SELECT 1 FROM [AspNetUsers] WHERE [Id] = N'7c1e4a20-0002-4b6e-9a01-000000000002') INSERT INTO [AspNetUsers] ([Id],[Nombres],[Apellidos],[UserName],[NormalizedUserName],[Email],[NormalizedEmail],[EmailConfirmed],[PasswordHash],[SecurityStamp],[ConcurrencyStamp],[PhoneNumberConfirmed],[TwoFactorEnabled],[LockoutEnabled],[AccessFailedCount]) VALUES (N'7c1e4a20-0002-4b6e-9a01-000000000002', N'Carlos Eduardo', N'Andrade Villac°s', N'cliente02', N'CLIENTE02', N'cliente02@yahoo.com', N'CLIENTE02@YAHOO.COM', 1, N'AQAAAAIAAYagAAAAEBtLu2OyOgzD83gIfIsYFLEdHfp0GaTHoKKTaWhsik6ix29PBpd+UgnJoukRvR6eyg==', N'JRC3RDROSYYQKOIOS33G4CRFCUWUT2B6', N'57930ff5-cef0-4475-b765-dc964d3012ce', 0, 0, 1, 0);
IF NOT EXISTS (SELECT 1 FROM [AspNetUsers] WHERE [Id] = N'7c1e4a20-0003-4b6e-9a01-000000000003') INSERT INTO [AspNetUsers] ([Id],[Nombres],[Apellidos],[UserName],[NormalizedUserName],[Email],[NormalizedEmail],[EmailConfirmed],[PasswordHash],[SecurityStamp],[ConcurrencyStamp],[PhoneNumberConfirmed],[TwoFactorEnabled],[LockoutEnabled],[AccessFailedCount]) VALUES (N'7c1e4a20-0003-4b6e-9a01-000000000003', N'Diego Sebasti†n', N'Zambrano Loor', N'cliente03', N'CLIENTE03', N'cliente03@hotmail.com', N'CLIENTE03@HOTMAIL.COM', 1, N'AQAAAAIAAYagAAAAEL+tnfSyo7/radtMNM5ltuUh3/zR3XKbz+eWdQLJ4jmWHPVMBjuHWicyvT9z6fe79Q==', N'GI3PHGBDDOTHXYKKLCIPJJZP2J7AY6RN', N'85249338-282a-4dec-99ae-1ddedbfe49ac', 0, 0, 1, 0);
IF NOT EXISTS (SELECT 1 FROM [AspNetUsers] WHERE [Id] = N'7c1e4a20-0004-4b6e-9a01-000000000004') INSERT INTO [AspNetUsers] ([Id],[Nombres],[Apellidos],[UserName],[NormalizedUserName],[Email],[NormalizedEmail],[EmailConfirmed],[PasswordHash],[SecurityStamp],[ConcurrencyStamp],[PhoneNumberConfirmed],[TwoFactorEnabled],[LockoutEnabled],[AccessFailedCount]) VALUES (N'7c1e4a20-0004-4b6e-9a01-000000000004', N'Gabriela Fernanda', N'Herrera Castillo', N'cliente04', N'CLIENTE04', N'cliente04@gmail.com', N'CLIENTE04@GMAIL.COM', 1, N'AQAAAAIAAYagAAAAEAWCl5+G73ZigUsxXNv90S+n/Rs88ezsoIm6ICT6SqUSnLj4sNV5kvgHnaT0wxuijg==', N'VJDC44SWPKSDJ5K65LBGUY5B33XE7ZBN', N'2dc9915f-0c89-48b5-9d14-2eedfa86b666', 0, 0, 1, 0);
IF NOT EXISTS (SELECT 1 FROM [AspNetUsers] WHERE [Id] = N'7c1e4a20-0005-4b6e-9a01-000000000005') INSERT INTO [AspNetUsers] ([Id],[Nombres],[Apellidos],[UserName],[NormalizedUserName],[Email],[NormalizedEmail],[EmailConfirmed],[PasswordHash],[SecurityStamp],[ConcurrencyStamp],[PhoneNumberConfirmed],[TwoFactorEnabled],[LockoutEnabled],[AccessFailedCount]) VALUES (N'7c1e4a20-0005-4b6e-9a01-000000000005', N'Sebasti†n AndrÇs', N'Guerrero Le¢n', N'cliente05', N'CLIENTE05', N'cliente05@yahoo.com', N'CLIENTE05@YAHOO.COM', 1, N'AQAAAAIAAYagAAAAEIFmhwDpISCTpkP9Ss53GkA3/f4ZOo5E8ynpJf3rjaPxaCChdJ62AzUczCEzKI6i5w==', N'AXXUPL3OO63S3FZP3NBGZN2BJXHENHMM', N'418f86a9-a2be-4aa7-9fd8-2d92fdc24f33', 0, 0, 1, 0);
IF NOT EXISTS (SELECT 1 FROM [AspNetUsers] WHERE [Id] = N'90367b12-982a-49ed-b295-c74bb2360220') INSERT INTO [AspNetUsers] ([Id],[Nombres],[Apellidos],[UserName],[NormalizedUserName],[Email],[NormalizedEmail],[EmailConfirmed],[PasswordHash],[SecurityStamp],[ConcurrencyStamp],[PhoneNumberConfirmed],[TwoFactorEnabled],[LockoutEnabled],[AccessFailedCount]) VALUES (N'90367b12-982a-49ed-b295-c74bb2360220', N'Agente', N'Counter', N'counter01', N'COUNTER01', N'counter@aerolineavip.ec', N'COUNTER@AEROLINEAVIP.EC', 1, N'AQAAAAIAAYagAAAAEOpAby7DNf/8NtLkV3zxvLeOW4ow6zrko7a7iRVu4EmPEA0yE0mS3FEot9vtPPrIWQ==', N'IIVBUGLLZKO46H35G3SBFPTZZNOEXYWM', N'ae7e65a5-a41e-4125-858a-411e51823ef0', 0, 0, 1, 0);
IF NOT EXISTS (SELECT 1 FROM [AspNetUsers] WHERE [Id] = N'bb85b2e9-e5cb-4d9e-a3bf-00aa8e717e90') INSERT INTO [AspNetUsers] ([Id],[Nombres],[Apellidos],[UserName],[NormalizedUserName],[Email],[NormalizedEmail],[EmailConfirmed],[PasswordHash],[SecurityStamp],[ConcurrencyStamp],[PhoneNumberConfirmed],[TwoFactorEnabled],[LockoutEnabled],[AccessFailedCount]) VALUES (N'bb85b2e9-e5cb-4d9e-a3bf-00aa8e717e90', N'JosÇ Mar°a', N'Sandoval Espinosa', N'superusuario', N'SUPERUSUARIO', N'superusuario@aerolineavip.ec', N'SUPERUSUARIO@AEROLINEAVIP.EC', 1, N'AQAAAAIAAYagAAAAEMVp677mbmh+tFsRkenGKq7SYHQ6F9IpKoyOrFLaygs8exVVx8MAA42XqhETA+vysw==', N'ZYISPKMZOSQ3S6IOIOFUTMEOQW2VF4A3', N'6e53521e-f15a-4beb-b0d1-483639b10db3', 0, 0, 1, 0);
IF NOT EXISTS (SELECT 1 FROM [AspNetUserRoles] WHERE [UserId] = N'7c1e4a20-0001-4b6e-9a01-000000000001' AND [RoleId] = N'13e37be0-47ab-42bc-921e-0fc9a66e4a9f') INSERT INTO [AspNetUserRoles] ([UserId],[RoleId]) VALUES (N'7c1e4a20-0001-4b6e-9a01-000000000001', N'13e37be0-47ab-42bc-921e-0fc9a66e4a9f');
IF NOT EXISTS (SELECT 1 FROM [AspNetUserRoles] WHERE [UserId] = N'7c1e4a20-0002-4b6e-9a01-000000000002' AND [RoleId] = N'13e37be0-47ab-42bc-921e-0fc9a66e4a9f') INSERT INTO [AspNetUserRoles] ([UserId],[RoleId]) VALUES (N'7c1e4a20-0002-4b6e-9a01-000000000002', N'13e37be0-47ab-42bc-921e-0fc9a66e4a9f');
IF NOT EXISTS (SELECT 1 FROM [AspNetUserRoles] WHERE [UserId] = N'7c1e4a20-0003-4b6e-9a01-000000000003' AND [RoleId] = N'13e37be0-47ab-42bc-921e-0fc9a66e4a9f') INSERT INTO [AspNetUserRoles] ([UserId],[RoleId]) VALUES (N'7c1e4a20-0003-4b6e-9a01-000000000003', N'13e37be0-47ab-42bc-921e-0fc9a66e4a9f');
IF NOT EXISTS (SELECT 1 FROM [AspNetUserRoles] WHERE [UserId] = N'7c1e4a20-0004-4b6e-9a01-000000000004' AND [RoleId] = N'13e37be0-47ab-42bc-921e-0fc9a66e4a9f') INSERT INTO [AspNetUserRoles] ([UserId],[RoleId]) VALUES (N'7c1e4a20-0004-4b6e-9a01-000000000004', N'13e37be0-47ab-42bc-921e-0fc9a66e4a9f');
IF NOT EXISTS (SELECT 1 FROM [AspNetUserRoles] WHERE [UserId] = N'7c1e4a20-0005-4b6e-9a01-000000000005' AND [RoleId] = N'13e37be0-47ab-42bc-921e-0fc9a66e4a9f') INSERT INTO [AspNetUserRoles] ([UserId],[RoleId]) VALUES (N'7c1e4a20-0005-4b6e-9a01-000000000005', N'13e37be0-47ab-42bc-921e-0fc9a66e4a9f');
IF NOT EXISTS (SELECT 1 FROM [AspNetUserRoles] WHERE [UserId] = N'90367b12-982a-49ed-b295-c74bb2360220' AND [RoleId] = N'd30f474c-39b8-4e4d-ab22-83a8d76fb9ba') INSERT INTO [AspNetUserRoles] ([UserId],[RoleId]) VALUES (N'90367b12-982a-49ed-b295-c74bb2360220', N'd30f474c-39b8-4e4d-ab22-83a8d76fb9ba');
IF NOT EXISTS (SELECT 1 FROM [AspNetUserRoles] WHERE [UserId] = N'6e5b69bc-b466-4762-994f-8c5bca956abb' AND [RoleId] = N'e3f09dd6-5092-43cb-b61d-899771d06c00') INSERT INTO [AspNetUserRoles] ([UserId],[RoleId]) VALUES (N'6e5b69bc-b466-4762-994f-8c5bca956abb', N'e3f09dd6-5092-43cb-b61d-899771d06c00');
IF NOT EXISTS (SELECT 1 FROM [AspNetUserRoles] WHERE [UserId] = N'bb85b2e9-e5cb-4d9e-a3bf-00aa8e717e90' AND [RoleId] = N'ef095173-aa40-43c6-899e-7911fb8b98ee') INSERT INTO [AspNetUserRoles] ([UserId],[RoleId]) VALUES (N'bb85b2e9-e5cb-4d9e-a3bf-00aa8e717e90', N'ef095173-aa40-43c6-899e-7911fb8b98ee');
GO
