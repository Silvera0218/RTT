import os        
import openpyxl
# 调试代码
# from singleton import singleton_func
# 正式代码
from cls.singleton import singleton_func
import fnv_hash

@singleton_func
class FnvHash(object):
    def __init__(self, m, n):
        pass

    def fnv1a_32(self, s, seed=2166136261):
        if s is None:
            s = ''
        if not isinstance(s, (bytes, bytearray)):
            s = str(s).encode('utf-8')

        h = seed & 0xFFFFFFFF
        for b in s:
            h ^= b
            h = (h * 16777619) & 0xFFFFFFFF
        return h


    def fnv1a_64(self, s, seed=14695981039346656037):
        if s is None:
            s = ''
        if not isinstance(s, (bytes, bytearray)):
            s = str(s).encode('utf-8')

        h = seed & 0xFFFFFFFFFFFFFFFF
        for b in s:
            h ^= b
            h = (h * 1099511628211) & 0xFFFFFFFFFFFFFFFF

        # ⭐ 关键一步：清掉最高符号位，保证落在 C# long 范围
        h &= 0x7FFFFFFFFFFFFFFF

        return h
   