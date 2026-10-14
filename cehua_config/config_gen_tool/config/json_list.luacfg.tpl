<?py import helper ?>
[
<?py _index = 0 ?>
<?py for data in all_data: ?>
<?py if _index == len(all_data)-1:?>
    {
		<?py for k,v in col_dict.items(): ?>
			<?py if data.__contains__(k) and data[k]!="" : ?>
		${helper.format_json_key(k)} : ${helper.format_json_value(data[k],v["type"])},
		    <?py #endif ?>
		<?py #endfor ?>
		"_index" : ${_index}
    }
<?py else: ?>
    {
		<?py for k,v in col_dict.items(): ?>
			<?py if data.__contains__(k) and data[k]!="" : ?>
		${helper.format_json_key(k)} : ${helper.format_json_value(data[k],v["type"])},
		    <?py #endif ?>
		<?py #endfor ?>
		"_index" : ${_index}
    },
<?py #endif ?>
<?py _index =_index+1 ?>
<?py #endfor ?>
]