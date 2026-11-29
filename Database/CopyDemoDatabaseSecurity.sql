-- Used by 03_ResetDatabase.ps1 before replacing the existing demo database.
-- The caller supplies validated database identifiers and holds the promotion lock.
DECLARE @securitySql nvarchar(max);
DECLARE @owner sysname = (
    SELECT SUSER_SNAME(owner_sid) FROM sys.databases WHERE name = N'__SOURCE_DATABASE__'
);

IF @owner IS NULL OR EXISTS (
    SELECT 1
    FROM [__SOURCE_DATABASE__].sys.database_principals AS p
    LEFT JOIN sys.server_principals AS l ON l.sid = p.sid
    WHERE p.principal_id > 4 AND p.is_fixed_role = 0
      AND NOT (
          (p.type = 'R' AND p.owning_principal_id = 1)
          OR (p.type IN ('S', 'U', 'G') AND l.name IS NOT NULL AND l.type IN ('S', 'U', 'G'))
      )
)
    THROW 50035, 'Cannot preserve all database principals. The existing demo database was kept.', 1;

IF EXISTS (SELECT 1 FROM [__SOURCE_DATABASE__].sys.objects WHERE is_ms_shipped = 0 AND principal_id IS NOT NULL)
    OR EXISTS (SELECT 1 FROM [__SOURCE_DATABASE__].sys.schemas WHERE schema_id = 1 AND principal_id <> 1)
    OR EXISTS (SELECT 1 FROM [__SOURCE_DATABASE__].sys.schemas WHERE schema_id BETWEEN 5 AND 16383)
    THROW 50037, 'Cannot preserve custom schema or object ownership. The existing demo database was kept.', 1;

SELECT @securitySql = STRING_AGG(CONVERT(nvarchar(max), cmd), NCHAR(10))
FROM (
    SELECT N'CREATE ROLE ' + QUOTENAME(p.name) + N' AUTHORIZATION dbo;' AS cmd
    FROM [__SOURCE_DATABASE__].sys.database_principals AS p
    WHERE p.type = 'R' AND p.is_fixed_role = 0 AND p.principal_id > 4 AND p.name <> N'pos_app'
    UNION ALL
    SELECT N'CREATE USER ' + QUOTENAME(p.name) + N' FOR LOGIN ' + QUOTENAME(l.name)
        + COALESCE(N' WITH DEFAULT_SCHEMA = ' + QUOTENAME(p.default_schema_name), N'')
        + N'; REVOKE CONNECT FROM ' + QUOTENAME(p.name) + N';'
    FROM [__SOURCE_DATABASE__].sys.database_principals AS p
    JOIN sys.server_principals AS l ON l.sid = p.sid
    WHERE p.principal_id > 4 AND p.type IN ('S', 'U', 'G')
) AS principals;
IF @securitySql IS NOT NULL EXEC [__STAGE_DATABASE__].sys.sp_executesql @securitySql;

SELECT @securitySql = STRING_AGG(CONVERT(nvarchar(max),
    N'ALTER ROLE ' + QUOTENAME(r.name) + N' ADD MEMBER ' + QUOTENAME(m.name) + N';'), NCHAR(10))
FROM [__SOURCE_DATABASE__].sys.database_role_members AS rm
JOIN [__SOURCE_DATABASE__].sys.database_principals AS r ON r.principal_id = rm.role_principal_id
JOIN [__SOURCE_DATABASE__].sys.database_principals AS m ON m.principal_id = rm.member_principal_id
WHERE m.principal_id > 4;
IF @securitySql IS NOT NULL EXEC [__STAGE_DATABASE__].sys.sp_executesql @securitySql;

DECLARE @permissions TABLE (minorId int NOT NULL, command nvarchar(max) NULL);
INSERT @permissions (minorId, command)
SELECT p.minor_id,
    CASE WHEN p.grantor_principal_id = 1 THEN
        CASE p.state WHEN 'D' THEN N'DENY ' WHEN 'R' THEN N'REVOKE ' ELSE N'GRANT ' END
        + p.permission_name
        + CASE p.class WHEN 0 THEN N''
            WHEN 1 THEN N' ON OBJECT::' + QUOTENAME(os.name) + N'.' + QUOTENAME(o.name)
                + CASE WHEN p.minor_id = 0 THEN N'' ELSE N' (' + QUOTENAME(c.name) + N')' END
            WHEN 3 THEN N' ON SCHEMA::' + QUOTENAME(s.name)
          END
        + CASE WHEN p.state = 'R' THEN N' FROM ' ELSE N' TO ' END + QUOTENAME(g.name)
        + CASE WHEN p.state = 'W' THEN N' WITH GRANT OPTION' ELSE N'' END + N';'
    END
FROM [__SOURCE_DATABASE__].sys.database_permissions AS p
JOIN [__SOURCE_DATABASE__].sys.database_principals AS g ON g.principal_id = p.grantee_principal_id
LEFT JOIN [__SOURCE_DATABASE__].sys.objects AS o ON p.class = 1 AND o.object_id = p.major_id
LEFT JOIN [__SOURCE_DATABASE__].sys.schemas AS os ON os.schema_id = o.schema_id
LEFT JOIN [__SOURCE_DATABASE__].sys.columns AS c ON c.object_id = o.object_id AND c.column_id = p.minor_id
LEFT JOIN [__SOURCE_DATABASE__].sys.schemas AS s ON p.class = 3 AND s.schema_id = p.major_id
WHERE (g.principal_id > 4 OR g.name IN (N'public', N'guest'))
    AND (p.class <> 1 OR p.major_id >= 0);

IF EXISTS (SELECT 1 FROM @permissions WHERE command IS NULL)
    THROW 50036, 'Cannot preserve all database permissions. The existing demo database was kept.', 1;

SELECT @securitySql = STRING_AGG(command, NCHAR(10)) WITHIN GROUP (ORDER BY minorId) FROM @permissions;
IF @securitySql IS NOT NULL EXEC [__STAGE_DATABASE__].sys.sp_executesql @securitySql;

SET @securitySql = N'ALTER AUTHORIZATION ON DATABASE::[__STAGE_DATABASE__] TO ' + QUOTENAME(@owner) + N';';
EXEC sys.sp_executesql @securitySql;
