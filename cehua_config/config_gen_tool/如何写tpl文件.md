### 目的

使用这种方式来导出配置的目的：

* 在导出配置时就完成对配置数据的预处理（可以提高些许性能）
* 将数据的预处理封装到配置文件里（使用者无需关心内部）


### 原理

该工具是使用python写的，通过读取excel文件，将一个sheet表格转为形如下格式的python列表：
```python
[
    {col1: cell_1_1_value, col2: cell_1_2_value, col3: cell_1_3_value},
    {col1: cell_2_1_value, col2: cell_2_2_value, col3: cell_2_3_value},
]
```

然后用户编写模板文件，使用上面的数据对模板文件进行渲染得到需要的配置文件


### 使用

* 1.在cfg_module.xml中添加配置，比如要导出英雄表：
```xml
<file excle_file='Y英雄表.xls'>
    <export tpl='data_hero_base.lua.tpl' type='s'>
        <dict data_key='all_data' sheet='configHero' begin_row='2'></dict>
    </export>
    <export tpl='configStarHero.lua.tpl' type='c'>
        <dict data_key='all_data' sheet='configStarHero' begin_row='2' sort_col='color'></dict>
    </export>
</file>
```
说明：
    * 上面excle_file对应的哪个excle文件，相同的excle文件只能有一个上面的配置；
    * export元素可以有多个，其tpl属性表示其使用的哪个.tpl文件，并对应着一个导出文件，如上面的通过data_hero_base.lua.tpl导出data_hero_base.lua文件；
    * type属性只能为's'或'c'，分别表示导出后端和前端
    * dict元素可以有多个，表示这个tpl文件要从哪些sheet中导出数据，data_key为数的变量名称，在tpl文件中将引用到，begin_row表示从哪一行开始读取数据（从0开始计数的），sort_col表示对哪一列进行倒叙排序

* 2.编写模块文件，以下为导出英雄表的tpl文件示例：
```python
<?py import helper ?>
<?py from collections import defaultdict ?>
data_hero = {
<?py for data in all_data: ?>
    [${data['id']*100 + data['quality']}] = {
        up_pieces         = ${data['up_pieces'] if data['up_pieces'] != '' else 0},
        hp_lv_add         = ${data['lvAddHp']},
        lv_add_first_add  = {str = ${data['lvAddStr']}, agile = ${data['lvAddDex']}, con = ${data['lvAddCon']}, intel = ${data['lvAddIntel']}, spirit = ${data['lvAddSpirit']}, luck = 0},
    },
<?py #endfor ?>
}

function data_hero:GetHero(type_id, quality)
    return data_hero[type_id*100+quality]
end

<?py max_quality = defaultdict(int) ?>
<?py for data in all_data: ?>
<?py    max_quality[data['id']] = max(data['quality'], max_quality[data['id']]) ?>
<?py #endfor ?>

local hero_max_quality_dict = {
<?py for key in max_quality: ?>
    [${key}] = ${max_quality[key]},
<?py #endfor ?>
}


function data_hero:GetHeroMaxQuality(type_id)
    return hero_max_quality_dict[type_id]
end
```
说明：
    * <?py  ?> 中的为python代码，${}中包裹的变量或者代码的求值将被替换掉，其他的没有包裹的字符串都将原样输出
    * <?py for data in all_data: ?> 这个为for循环，需要使用<?py #endfor ?>结束掉
    * <?py if some_condition: ?> 这个为if语句，需要使用<?py #endif ?>结束掉

* 3.helper.py扩展：
这里文件里定义了一些扩展方法，可以按需添加，用于封装一些通用的方法，方便在tpl文件中调用。

里面已经添加了一些比较通用的方法，写之前可以先查看下。

使用示例：
```python
<?py for import helper ?>
${helper.lua_split_items(data['items'])}
```

* 4.其他说明：
    * 如果遇到引号转义问题，使用as_escaped(some_str)来解决
    * 前端生成配置文件没有任何限制，只要是lua代码就可以了
    * 因为后端使用的是skynet框架，通过sharetable方式来加载配置数据的，而通过这种方式是不允许生成的.lua配置文件中的函数使用除函数体内的其他变量的，因此可能不会生成一些封装函数了（比如上面的GetHeroMaxQuality函数），而是把所有加工过的数据都丢到一张表中，如下：
    ```lua
    return {
        all_hero = {
            [1001000101] = {  -- type_id * 100 + quality
                up_pieces         = 20,
                break_down_pieces = 10,
                first_attr        = {str = 0, agile = 0, con = 0, intel = 0, spirit = 0, luck = 0},
                hp_lv_add         = 0,
                lv_add_first_add  = {str = 2.5, agile = 2, con = 3, intel = 1.5, spirit = 1.5, luck = 0},
                additon_attr      = {},
            },
            [1001000102] = {
                up_pieces         = 40,
                break_down_pieces = 30,
                first_attr        = {str = 0, agile = 0, con = 0, intel = 0, spirit = 0, luck = 0},
                hp_lv_add         = 0,
                lv_add_first_add  = {str = 3.5, agile = 2.5, con = 4.5, intel = 2, spirit = 2, luck = 0},
                additon_attr      = {},
            },
        },
        max_quality = {
            [10010001] = 6,
            [13010011] = 6,
            [12011011] = 6,
            [15016031] = 6,
            [14015021] = 6,
            [99999998] = 1,
            [99999999] = 1,
            [0] = 1,
        },
    }
    ```