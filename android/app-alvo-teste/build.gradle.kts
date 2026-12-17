plugins {
    id("com.android.application")
}

// App de mentira só para testar o bloqueio de apps (A03). Não vai para o usuário.
android {
    namespace = "br.foco.alvo"
    compileSdk {
        version = release(37) { minorApiLevel = 2 }
    }
    defaultConfig {
        applicationId = "br.foco.alvo"
        minSdk = 29
        targetSdk = 37
        versionCode = 1
        versionName = "1.0"
    }
    compileOptions {
        sourceCompatibility = JavaVersion.VERSION_17
        targetCompatibility = JavaVersion.VERSION_17
    }
}
