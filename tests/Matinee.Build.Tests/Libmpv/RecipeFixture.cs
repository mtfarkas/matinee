namespace Matinee.Build.Tests.Libmpv;

/// <summary>A tiny shinchiro-shaped recipe in a temp folder: packages/*.cmake and toolchain/**/*.cmake.</summary>
internal sealed class RecipeFixture : IDisposable
{
    public string Dir { get; } = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "matinee recipe " + Guid.NewGuid().ToString("N"))).FullName;

    public RecipeFixture(bool withDefaults = true)
    {
        if (!withDefaults) return;
        Write("packages/libass.cmake", """
            ExternalProject_Add(libass
                DEPENDS harfbuzz
                GIT_REPOSITORY https://github.com/libass/libass.git
                SOURCE_DIR ${SOURCE_LOCATION}
                GIT_CLONE_FLAGS "--filter=tree:0"
                GIT_TAG main
                UPDATE_COMMAND ""
                LOG_DOWNLOAD 1
            )
            force_rebuild_git(libass)
            """);
        Write("packages/libplacebo.cmake", """
            ExternalProject_Add(libplacebo
                GIT_REPOSITORY https://github.com/haasn/libplacebo.git
                SOURCE_DIR ${SOURCE_LOCATION}
                GIT_CLONE_FLAGS "--depth=1 --filter=tree:0"
                GIT_SUBMODULES ""
                UPDATE_COMMAND ""
                COMMAND bash -c "rm -rf <SOURCE_DIR>/3rdparty/glad"
            )
            """);
        Write("packages/zlib.cmake", """
            ExternalProject_Add(zlib
                GIT_REPOSITORY https://github.com/zlib-ng/zlib-ng.git
                GIT_TAG 2.2.4
            )
            """);
        Write("packages/gmp.cmake", """
            ExternalProject_Add(gmp
                URL https://ftp.gnu.org/gnu/gmp/gmp-6.3.0.tar.xz
                URL_HASH SHA256=a3c2b80201b89e68616f4ad30bc66aee4927c3ce50e33929ca819d5c43538898
                DOWNLOAD_DIR ${SOURCE_LOCATION}
            )
            """);
        Write("packages/x265.cmake", """
            ExternalProject_Add(x265
                URL https://example.org/x265.tar.gz
                DOWNLOAD_DIR ${SOURCE_LOCATION}
            )
            ExternalProject_Add(x265-10bit
                DEPENDS x265
                DOWNLOAD_COMMAND ""
                SOURCE_DIR ${SOURCE_LOCATION}
            )
            """);
        Write("toolchain/gcc/gcc.cmake", """
            ExternalProject_Add(gcc
                URL https://ftp.gnu.org/gnu/gcc/gcc-14.4.0/gcc-14.4.0.tar.xz
                URL_HASH SHA512=725ed8bdd43ef1726ffe8b5e8615a13e247fac9575b7626ae013a2975d000ea213212dc414b2f2631ac4785c1c8beca85555222faf9904d3b2fa6a3807a83a15
            )
            """);
    }

    public void Write(string relative, string text)
    {
        var path = Path.Combine(Dir, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text.Replace("\r\n", "\n") + "\n");
    }

    public string Read(string relative) => File.ReadAllText(Path.Combine(Dir, relative));

    public void Dispose()
    {
        if (Directory.Exists(Dir)) Directory.Delete(Dir, recursive: true);
    }
}
