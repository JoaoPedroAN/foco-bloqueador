import unittest
from erro_transporte import classificar

class Transporte(unittest.TestCase):
    def test_winsock(self):
        self.assertEqual("PermissionError10013", classificar(OSError(10013, "negado")))
        self.assertEqual("ConnectionRefusedError10061", classificar(OSError(10061, "recusado")))
        self.assertEqual("OSError", classificar(OSError("desconhecido")))
        self.assertEqual("TimeoutError", classificar(TimeoutError()))
        self.assertEqual("PermissionError13", classificar(PermissionError(13, "negado")))

