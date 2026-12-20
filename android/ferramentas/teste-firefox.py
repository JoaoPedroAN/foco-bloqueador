"""Contrato da evidência de destino no Firefox 162, independente de DNS e conteúdo."""
import unittest
from firefox_pagina import destino_firefox


class DestinoFirefoxTeste(unittest.TestCase):
    def barra(self, valor):
        return {"package": "org.mozilla.firefox", "resource-id": "ADDRESSBAR_URL_BOX",
                "content-desc": f" {valor}. Search or enter address"}

    def test_destino_na_tag_compose(self):
        self.assertTrue(destino_firefox([self.barra("instagram.com")]))

    def test_host_parecido_nao_confirma_destino(self):
        self.assertFalse(destino_firefox([self.barra("instagram.com.example.org")]))

    def test_consulta_em_site_livre_nao_confirma_destino(self):
        self.assertFalse(destino_firefox([self.barra("https://example.org/?q=instagram.com")]))

    def test_pacote_e_tag_devem_coincidir_no_mesmo_no(self):
        barra = self.barra("instagram.com")
        self.assertFalse(destino_firefox([dict(barra, package="outro"),
                                          dict(barra, **{"resource-id": "titulo"})]))


if __name__ == "__main__":
    unittest.main(verbosity=2)
