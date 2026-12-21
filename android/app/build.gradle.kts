plugins {
    id("com.android.application")
    id("org.jetbrains.kotlin.plugin.compose")
}

android {
    namespace = "br.foco.bloqueador"
    compileSdk {
        version = release(37) { minorApiLevel = 2 }
    }

    defaultConfig {
        applicationId = "br.foco.bloqueador"
        minSdk = 29
        targetSdk = 37
        versionCode = 4
        versionName = "1.0.2"
        testInstrumentationRunner = "androidx.test.runner.AndroidJUnitRunner"
    }

    val ksPath = System.getenv("FOCO_KEYSTORE_PATH")?.takeIf { it.isNotBlank() }
    val ksPass = System.getenv("FOCO_KEYSTORE_PASS")?.takeIf { it.isNotBlank() }
    val ksAlias = System.getenv("FOCO_KEY_ALIAS")?.takeIf { it.isNotBlank() }
    val ksKeyPass = System.getenv("FOCO_KEY_PASS")?.takeIf { it.isNotBlank() }
    val ksFile = ksPath?.let { file(it) }?.takeIf { it.exists() }
    val temKeystore = ksFile != null && ksPass != null && ksAlias != null && ksKeyPass != null
    if (ksFile != null && ksPass != null && ksAlias != null && ksKeyPass != null) {
        signingConfigs {
            create("release") {
                storeFile = ksFile
                storePassword = ksPass
                keyAlias = ksAlias
                keyPassword = ksKeyPass
            }
        }
    }

    buildTypes {
        getByName("release") {
            isMinifyEnabled = false
            signingConfig = if (temKeystore) {
                signingConfigs.getByName("release")
            } else {
                signingConfigs.getByName("debug")
            }
        }
    }

    flavorDimensions += "ambiente"
    productFlavors {
        // Build de desenvolvimento: pacote próprio, sessões de 1 a 5 min (PLANO 3.3).
        create("dev") {
            dimension = "ambiente"
            applicationIdSuffix = ".dev"
            resValue("string", "app_name", "Foco Dev")
            buildConfigField("int", "SESSAO_MINIMA_MIN", "1")
            buildConfigField("int", "SESSAO_MAXIMA_MIN", "5")
            buildConfigField("boolean", "EH_DEV", "true")
        }
        // Build de produção: sessões de 5 min a 12 h.
        create("prod") {
            dimension = "ambiente"
            resValue("string", "app_name", "Foco")
            buildConfigField("int", "SESSAO_MINIMA_MIN", "5")
            buildConfigField("int", "SESSAO_MAXIMA_MIN", "720")
            buildConfigField("boolean", "EH_DEV", "false")
        }
    }

    buildFeatures {
        compose = true
        buildConfig = true
        resValues = true
    }

    compileOptions {
        sourceCompatibility = JavaVersion.VERSION_17
        targetCompatibility = JavaVersion.VERSION_17
    }

    testOptions {
        unitTests.isReturnDefaultValues = true
        // Os testes JVM leem os MESMOS casos do Windows (especificacao/ na raiz do repositório).
        unitTests.all {
            it.systemProperty("foco.especificacao", rootProject.projectDir.parentFile.resolve("especificacao").absolutePath)
        }
    }

    // A lista padrão (listas/padrao*.json) é a mesma do Windows: entra como recurso, sem cópia.
    sourceSets.getByName("main").resources.srcDir("../../listas")
}

// O APK de produção não leva a lista de teste (listas/padrao-dev.json).
androidComponents {
    onVariants(selector().withFlavor("ambiente" to "prod")) { variante ->
        variante.packaging.resources.excludes.add("padrao-dev.json")
    }
}

dependencies {
    val bom = platform("androidx.compose:compose-bom:2026.12.00")
    implementation(bom)
    implementation("androidx.work:work-runtime:2.10.1")
    implementation("androidx.compose.material3:material3")
    implementation("androidx.compose.ui:ui")
    implementation("androidx.activity:activity-compose:1.13.0")

    testImplementation("junit:junit:4.13.2")
    testImplementation("org.json:json:20261213")

    androidTestImplementation(bom)
    androidTestImplementation("androidx.test.uiautomator:uiautomator:2.3.0")
    androidTestImplementation("androidx.test.ext:junit:1.3.0")
    androidTestImplementation("androidx.test:runner:1.7.0")
    androidTestImplementation("androidx.compose.ui:ui-test-junit4")
    debugImplementation("androidx.compose.ui:ui-test-manifest")
}
