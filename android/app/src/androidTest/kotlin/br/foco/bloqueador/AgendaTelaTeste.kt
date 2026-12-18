package br.foco.bloqueador

import androidx.compose.ui.test.*
import androidx.compose.ui.test.junit4.createAndroidComposeRule
import org.junit.Rule
import org.junit.Test

class AgendaTelaTeste {
    @get:Rule val regra = createAndroidComposeRule<MainActivity>()

    @Test fun checklistEHorarios() {
        regra.onNodeWithText("Alarmes exatos:", substring = true).performScrollTo().assertIsDisplayed()
        regra.onNodeWithText("Horários").performScrollTo().performClick()
        regra.onNodeWithText("Salvar horário").performScrollTo().assertIsDisplayed()
        Shell.foto("a08-01-horarios")
    }
}
