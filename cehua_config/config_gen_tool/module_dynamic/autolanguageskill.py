import os
import openpyxl
# 调试代码
# from singleton import singleton_func
# 正式代码
from cls.singleton import singleton_func

@singleton_func
class AutoLanguageSkill(object):
    def __init__(self, m, n):
        self.load = False
        self.key2value = {}
        self.value2key = {}
        self.startindex = 5
        self.addkey2value = {}
        self.addvalue2key = {}
        self.languagerecords = []
        self.sheetname = "自动生成语言配置表|AutoLanguageConfig"
        self.savefile = 'AutoLanguageConfigSkill_自动生成语言配置表-技能.xlsx'

    def checkautolanguagefile(self):
        if not os.path.exists(self.savefile):
            # raise FileNotFoundError("AutoLanguage dir not found: "+self.savefile)
            workbook = openpyxl.Workbook()
            addSheet = workbook.active
            addSheet.title = self.sheetname
            addSheet["A1"] = ""
            addSheet["A2"] = "string"
            addSheet["A3"] = "id"
            addSheet["A4"] = "client/json/server"
            addSheet["B1"] = "内容"
            addSheet["B2"] = "string"

            addSheet["B3"] = "text"
            addSheet["B4"] = "client/json/server"
            workbook.save(self.savefile)

    def loadAutoLanguage(self, path):
        # if os.path.basename(self.path) == "AutoLanguageConfig_自动生成语言配置表.xlsx":
        #     return
        if self.load:
            return
        dir = os.path.dirname(path)
        if dir != '':
            self.savefile = dir + "/" + 'AutoLanguageConfigSkill_自动生成语言配置表-技能.xlsx'
        self.checkautolanguagefile()
        self.load = True
        workbook = openpyxl.load_workbook(filename=self.savefile)
        sheet = workbook.active
        while True:
            key = sheet["A" + str(self.startindex)].value
            if key == None or key.strip() == '':
                break
            value = sheet["B" + str(self.startindex)].value
            self.key2value.setdefault(key, value)
            self.value2key.setdefault(value, key)
            self.startindex = self.startindex + 1
        workbook.close()

    def saveautolanguage(self):
        if len(self.addkey2value) == 0:
            return
            
        print("===================saveautolanguageSkill:把文件保存到了: " + self.savefile)
        workbook = openpyxl.load_workbook(filename=self.savefile)
        sheet = workbook.active
        for key in self.addkey2value:
            if key.endswith('.0'):  # may read is like "123.0"
                try:
                    key = str(int(float(key)))
                except ValueError:
                    key = self.stringescape(str(key))
            value = self.addkey2value[key]
            self.key2value.setdefault(key, value)
            self.value2key.setdefault(value, key)
            sheet["A" + str(self.startindex)] = key
            sheet["B" + str(self.startindex)] = value
            self.startindex = self.startindex + 1
        workbook.save(filename=self.savefile)
        self.addvalue2key.clear()
        self.addkey2value.clear()

    def addvalue(self, name, value, exportmark, rowfirsttext):
        if value in self.value2key:
            key = self.value2key[value]
        elif value in self.addvalue2key:
            key = self.addvalue2key[value]
        else:
            # key = exportmark + '_' + name + '_{}'.format(rowfirsttext)
            # self.addkey2value.setdefault(key, value)
            # self.addvalue2key.setdefault(value, key)
            key = exportmark + '_' + name + '_{}'.format(rowfirsttext)
            if (key in self.key2value) or (key in self.addkey2value):
                index = 1
                v = key + "_" + str(index)
                while (v in self.key2value) or (v in self.addkey2value):
                    index = index + 1
                    v = key + "_" + str(index)
                key = v
            self.addkey2value.setdefault(key, value)
            self.addvalue2key.setdefault(value, key)


        return key
